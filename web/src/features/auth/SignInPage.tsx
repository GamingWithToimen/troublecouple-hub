import { GameArt } from "../../components/media/GameArt";
import { Icon } from "../../components/ui/Icon";

/** Sign-in screen from the prototype. Twitch sign-in with the shared channel account is wired in Phase 3 (D2c). */
export function SignInPage() {
  return (
    <div className="app auth">
      <div id="auth" style={{ display: "block" }}>
        <div className="authwrap">
          <div className="authart">
            <GameArt game="Just Chatting" seed={7} />
            <div className="authcopy">
              <span className="brand" style={{ padding: 0, color: "#fff" }}>
                <svg className="logo" aria-hidden="true">
                  <use href="#logo" />
                </svg>
                <span className="bname">
                  TroubleCouple<small style={{ color: "rgba(255,255,255,.75)" }}>Creator hub</small>
                </span>
              </span>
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
            <div className="authcard">
              <div>
                <h2 style={{ fontSize: 26 }}>Sign in</h2>
                <p className="mut" style={{ marginTop: 6 }}>
                  Use the troublecouple Twitch account. Only that account can open the hub.
                </p>
              </div>
              <button type="button" className="btn twitch lg" disabled aria-describedby="signin-note">
                <Icon name="radio" />
                Continue with Twitch
              </button>
              <p id="signin-note" className="dim" style={{ fontSize: 13 }}>
                Signing in is switched on in Phase 3.
              </p>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}
