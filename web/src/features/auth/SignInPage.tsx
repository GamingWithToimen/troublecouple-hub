import { Link, Navigate, useSearchParams } from "react-router";
import { GameArt } from "../../components/media/GameArt";
import { Alert } from "../../components/ui/Alert";
import { Badge } from "../../components/ui/Badge";
import { Icon } from "../../components/ui/Icon";
import { useSession } from "./api";

const ERRORS: Record<string, string> = {
  not_allowed: "That Twitch account can't open this hub. Sign in with the TroubleCouple channel account.",
  failed: "Signing in didn't complete. Try again.",
};

/** Sign-in and the first-run setup step from the prototype, following D2c (one shared channel account). */
export function SignInPage() {
  const [params] = useSearchParams();
  const session = useSession();
  const setup = params.get("step") === "setup";
  const returnUrl = params.get("returnUrl") ?? "/";

  if (!setup && session.data) return <Navigate to={returnUrl.startsWith("/") ? returnUrl : "/"} replace />;

  const error = params.get("error");
  const signedIn = setup ? session.data : null;

  return (
    <div className="app auth">
      <div id="auth" style={{ display: "block" }}>
        <div className="authwrap">
          <div className="authart">
            <GameArt game="Just Chatting" seed={7} />
            <div className="authcopy">
              <h2>Streams, clips, community and Discord in one place.</h2>
              <ul>
                {[
                  "Plan your Twitch schedule and post it to Discord automatically",
                  "Play with your community: sessions, slots and waitlists",
                  "See what works with clear stream analytics",
                ].map((t) => (
                  <li key={t}>
                    <Icon name="check" size="sm" />
                    {t}
                  </li>
                ))}
              </ul>
            </div>
          </div>
          <div className="authside">
            {signedIn ? (
              <div className="authcard">
                <Badge status="connected" style={{ alignSelf: "flex-start" }}>
                  Signed in as {signedIn.user.twitchLogin ?? "troublecouple"}
                </Badge>
                <div>
                  <h2 style={{ fontSize: 28, letterSpacing: "-.025em" }}>
                    Welcome, {signedIn.user.displayName}. {signedIn.integrations.discord === "connected" ? "You are all set." : "One step left."}
                  </h2>
                  <p className="mut" style={{ marginTop: 8 }}>
                    You can do this later from Settings.
                  </p>
                </div>
                <div className="setup">
                  <div className="sstep done">
                    <span className="nico">
                      <Icon name="check" size="sm" />
                    </span>
                    <div className="tx">
                      <b>Connect Twitch</b>
                      <span>Connected while you signed in.</span>
                    </div>
                  </div>
                  <div className={signedIn.integrations.discord === "connected" ? "sstep done" : "sstep"}>
                    <span className="nico">2</span>
                    <div className="tx">
                      <b>Connect Discord</b>
                      <span>Post go-live alerts and sync subscriber roles. Available in Phase 7.</span>
                    </div>
                    <button type="button" className="btn sm discord" disabled>
                      Connect
                    </button>
                  </div>
                </div>
                <Link className="btn pri lg" to="/" style={{ width: "100%" }}>
                  Go to dashboard
                </Link>
              </div>
            ) : (
              <div className="authcard">
                <svg className="logo" style={{ width: 48, height: 48 }} aria-hidden="true">
                  <use href="#logo" />
                </svg>
                <div>
                  <h2 style={{ fontSize: 28, letterSpacing: "-.025em" }}>Sign in to TroubleCouple Hub</h2>
                  <p className="mut" style={{ marginTop: 8 }}>
                    Use the TroubleCouple channel's Twitch account. Only that account can open the hub.
                  </p>
                </div>
                {error && (
                  <Alert tone="error" title="Could not sign you in">
                    {ERRORS[error] ?? ERRORS.failed}
                  </Alert>
                )}
                {/* A full page navigation: the API redirects to Twitch and back (OAuth + PKCE). */}
                <a className="btn twitch lg" style={{ width: "100%" }} href={`/api/auth/login/twitch?returnUrl=${encodeURIComponent(returnUrl)}`}>
                  <Icon name="radio" />
                  Continue with Twitch
                </a>
                <p className="dim" style={{ fontSize: 13 }}>
                  We only ask for the permissions the hub needs. You can review them on Twitch before you approve.
                </p>
              </div>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
