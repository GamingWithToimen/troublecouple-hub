-- Phase 11 performance check: two years of streams with per-minute viewer samples, for EXPLAIN ANALYZE on the
-- analytics and retention queries. ONLY for a throwaway database (foreign keys are switched off while seeding):
--   createdb tc_perf, apply the migrations to it, then psql -d tc_perf -f seed-year-of-samples.sql
SET session_replication_role = replica;

INSERT INTO streams (id, title, starts_at, duration_min, status, description, tags, post_discord_alert, sync_status,
                     created_by_user_id, created_at, updated_at, revision)
SELECT gen_random_uuid(), 'Seed stream ' || n,
       date_trunc('day', now()) - (n * interval '2 days 11 hours') + interval '19 hours',
       240, 'ended', '', '{}', false, 'synced', '00000000-0000-0000-0000-000000000001', now(), now(), 0
FROM generate_series(1, 300) AS n;

INSERT INTO stream_stats (stream_id, avg_viewers, peak_viewers, followers_gained, chat_messages, minutes_live, computed_at)
SELECT id, 80 + random() * 160, 300, 12, 900, 240, now() FROM streams WHERE title LIKE 'Seed stream %';

INSERT INTO stream_viewer_samples (stream_id, sampled_at, viewer_count, chat_messages)
SELECT s.id, s.starts_at + m * interval '1 minute', (60 + random() * 200)::int, (random() * 20)::int
FROM streams s, generate_series(0, 239) AS m
WHERE s.title LIKE 'Seed stream %';

SET session_replication_role = origin;
ANALYZE;
