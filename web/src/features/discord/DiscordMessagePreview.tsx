import { GameArt } from "../../components/media/GameArt";
import { Icon } from "../../components/ui/Icon";
import { previewParts } from "./template";

/** Prototype discordPreview(): how TC Bot's go-live post will look, updated on every keystroke. */
export function DiscordMessagePreview({ template, title, game, time, role, channel }: { template: string; title: string; game: string; time: string; role: string; channel: string }) {
  const parts = previewParts(template, { streamer: "TroubleCouple", title, game, link: "twitch.tv/troublecouple", role });
  return (
    <div>
      <div className="dslabel">Preview in #{channel}</div>
      <div className="dmsg" aria-label={`Preview in #${channel}`} role="figure">
        <span className="av" style={{ background: "#5865f2" }}>
          <Icon name="bot" size="sm" />
        </span>
        <div style={{ flex: 1, minWidth: 0 }}>
          <div style={{ fontSize: 14 }}>
            <b style={{ color: "#fff" }}>TC Bot</b>
            <span className="bot">BOT</span> <small style={{ color: "#949ba4", fontSize: 12 }}>Today at {time}</small>
          </div>
          <p style={{ color: "#dbdee1", margin: "4px 0 8px", fontSize: 14 }}>
            {parts.map((p, i) =>
              p.kind === "mention" ? (
                <span key={i} className="mention">
                  {p.text}
                </span>
              ) : p.kind === "bold" ? (
                <b key={i}>{p.text}</b>
              ) : (
                <span key={i}>{p.text}</span>
              ),
            )}
          </p>
          <div className="embed">
            <div className="au">
              <svg className="logo" style={{ width: 20, height: 20 }} aria-hidden="true">
                <use href="#logo" />
              </svg>
              TroubleCouple is now live on Twitch
            </div>
            <span className="t">{title}</span>
            <span style={{ fontSize: 13 }}>Playing {game}</span>
            <div className="th">
              <GameArt game={game} seed={3} />
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}
