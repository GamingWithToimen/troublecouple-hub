import { BrowserRouter } from "react-router";
import { ToastProvider } from "../components/ui/Toast";
import { AppRoutes } from "./router";

export function App() {
  return (
    <BrowserRouter>
      <ToastProvider>
        <AppRoutes />
      </ToastProvider>
    </BrowserRouter>
  );
}
