import { Link } from "react-router";
import { EmptyState } from "../../components/ui/EmptyState";

export function NotFoundPage() {
  return (
    <section className="card">
      <EmptyState
        icon="search"
        title="Page not found"
        action={
          <Link className="btn pri" to="/">
            Go to the overview
          </Link>
        }
      >
        This address does not exist in the hub. Check the link or use the sidebar.
      </EmptyState>
    </section>
  );
}
