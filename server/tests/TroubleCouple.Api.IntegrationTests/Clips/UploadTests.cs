using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Clips;

/// <summary>Decision D31: mp4 clips uploaded to the hub sit next to the Twitch clips.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class UploadTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        // 4 KB instead of 500 MB, so the limit can be tested without a huge file.
        _factory = new HubFactory(db.ConnectionString, new Dictionary<string, string> { ["Media:MaxUploadBytes"] = "4096" });
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE clips, outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        _client = await _factory.CreateSignedInClientAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        if (Directory.Exists(_factory.MediaRoot))
        {
            Directory.Delete(_factory.MediaRoot, recursive: true);
        }
    }

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>())!;

    private static byte[] Box(string type, byte[] body)
    {
        var box = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
        body.CopyTo(box, 8);
        return box;
    }

    /// <summary>A tiny but real mp4 layout: ftyp, then moov with a version-0 mvhd (28.4 s), then media data.</summary>
    private static byte[] Mp4(int padding = 64)
    {
        var mvhd = new byte[100];
        BinaryPrimitives.WriteUInt32BigEndian(mvhd.AsSpan(12), 1000);
        BinaryPrimitives.WriteUInt32BigEndian(mvhd.AsSpan(16), 28_400);
        return [.. Box("ftyp", Encoding.ASCII.GetBytes("isom\0\0\u0002\0isomiso2avc1mp41")), .. Box("moov", Box("mvhd", mvhd)), .. Box("mdat", new byte[padding])];
    }

    private async Task<HttpResponseMessage> Upload(byte[] bytes, string fileName, string? title = null)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        form.Add(file, "file", fileName);
        if (title is not null)
        {
            form.Add(new StringContent(title), "title");
        }

        return await _client.PostAsync(new Uri("/api/clips/upload", UriKind.Relative), form);
    }

    [Fact]
    public async Task Uploading_an_mp4_adds_a_draft_clip_and_the_hub_plays_it()
    {
        var bytes = Mp4();

        var response = await Upload(bytes, "Cake fail.mp4");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var clip = await Json(response);
        clip.GetProperty("kind").GetString().ShouldBe("upload");
        clip.GetProperty("title").GetString().ShouldBe("Cake fail");
        clip.GetProperty("status").GetString().ShouldBe("draft");
        clip.GetProperty("durationSec").GetInt32().ShouldBe(28);
        clip.GetProperty("creatorName").GetString().ShouldNotBeNullOrEmpty();
        var url = clip.GetProperty("url").GetString()!;

        var media = await _client.GetAsync(new Uri(url, UriKind.Relative));
        media.StatusCode.ShouldBe(HttpStatusCode.OK);
        media.Content.Headers.ContentType!.MediaType.ShouldBe("video/mp4");
        (await media.Content.ReadAsByteArrayAsync()).ShouldBe(bytes);

        using var range = new HttpRequestMessage(HttpMethod.Get, url);
        range.Headers.Range = new RangeHeaderValue(0, 9);
        var part = await _client.SendAsync(range);
        part.StatusCode.ShouldBe(HttpStatusCode.PartialContent); // the browser can seek in the video
        (await part.Content.ReadAsByteArrayAsync()).Length.ShouldBe(10);
    }

    [Fact]
    public async Task A_title_given_with_the_upload_is_used()
    {
        var clip = await Json(await Upload(Mp4(), "VID_20261124_1830.mp4", "Birthday cake fail"));

        clip.GetProperty("title").GetString().ShouldBe("Birthday cake fail");
    }

    [Fact]
    public async Task A_file_that_is_not_mp4_is_refused()
    {
        var response = await Upload(Encoding.ASCII.GetBytes("RIFF....AVI LIST not an mp4 at all"), "clip.avi");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(response)).GetProperty("errors").GetProperty("file")[0].GetString().ShouldBe("Only mp4 files can be uploaded.");
        (await Db(c => c.Clips.CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task A_file_over_the_limit_is_refused()
    {
        var response = await Upload(Mp4(padding: 5000), "long.mp4");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(response)).GetProperty("errors").GetProperty("file")[0].GetString().ShouldBe("The file is larger than 4 KB.");
        (await Db(c => c.Clips.CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task Uploads_have_their_own_type_and_count()
    {
        await Upload(Mp4(), "one.mp4");
        await Upload(Mp4(), "two.mp4");

        var page = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/clips?type=upload", UriKind.Relative));

        page.GetProperty("matching").GetInt32().ShouldBe(2);
        page.GetProperty("facets").GetProperty("uploads").GetInt32().ShouldBe(2);
        page.GetProperty("facets").GetProperty("clips").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Only_uploaded_clips_are_served_as_media()
    {
        var id = await Db(async c =>
        {
            var clip = Clip.FromTwitch(ClipKinds.Clip, "abc", "Twitch clip", null, null, "x", _factory.Clock.GetUtcNow(), 10, 1, "", "https://clips.twitch.tv/abc", null, null, _factory.Clock.GetUtcNow());
            c.Clips.Add(clip);
            await c.SaveChangesAsync();
            return clip.Id;
        });

        (await _client.GetAsync(new Uri($"/api/clips/{id}/media", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
    [Fact]
    public async Task Removing_an_upload_deletes_the_clip_and_its_file()
    {
        var url = (await Json(await Upload(Mp4(), "Cake fail.mp4"))).GetProperty("url").GetString()!;
        var id = Guid.Parse(url.Split('/')[3]);
        File.Exists(Path.Combine(_factory.MediaRoot, $"{id:N}.mp4")).ShouldBeTrue();

        var response = await _client.DeleteAsync(new Uri($"/api/clips/{id}", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Db(c => c.Clips.CountAsync())).ShouldBe(0);
        File.Exists(Path.Combine(_factory.MediaRoot, $"{id:N}.mp4")).ShouldBeFalse();
        (await _client.GetAsync(new Uri(url, UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_twitch_clip_cannot_be_removed_only_archived()
    {
        var id = await Db(async c =>
        {
            var clip = Clip.FromTwitch(ClipKinds.Clip, "abc", "Twitch clip", null, null, "x", _factory.Clock.GetUtcNow(), 10, 1, "", "https://clips.twitch.tv/abc", null, null, _factory.Clock.GetUtcNow());
            c.Clips.Add(clip);
            await c.SaveChangesAsync();
            return clip.Id;
        });

        var response = await _client.DeleteAsync(new Uri($"/api/clips/{id}", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("Only uploaded clips can be removed. Archive a Twitch clip to hide it.");
        (await Db(c => c.Clips.CountAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task Removing_a_clip_that_is_gone_is_not_found()
    {
        (await _client.DeleteAsync(new Uri($"/api/clips/{Guid.NewGuid()}", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
