import { ToastProvider } from "../components/ui/Toast";
import { DesignSystemPage } from "../features/design-system/DesignSystemPage";

/** Temporary frame until the AppShell and routing land in Phase 1 slice 6. */
export function App() {
  return (
    <ToastProvider>
      <div className="app">
        <div className="main">
          <div className="view">
            <span className="sr">TroubleCouple</span>
            <DesignSystemPage />
          </div>
        </div>
      </div>
    </ToastProvider>
  );
}
