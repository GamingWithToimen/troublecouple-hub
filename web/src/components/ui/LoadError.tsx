import { Button } from "./Button";
import { EmptyState } from "./EmptyState";

/** Unknown is not empty: what could not be loaded, and a way to ask again. */
export const LoadError = ({ title, onRetry }: { title: string; onRetry: () => void }) => (
  <EmptyState
    icon="warn"
    title={title}
    action={
      <Button size="sm" onClick={onRetry}>
        Try again
      </Button>
    }
  >
    It may still be there. The hub could not reach it just now.
  </EmptyState>
);
