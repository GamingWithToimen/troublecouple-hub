import { EmptyState } from "../../components/ui/EmptyState";
import type { IconName } from "../../components/ui/Icon";

interface PlaceholderPageProps {
  description: string;
  icon: IconName;
  phase: number;
  what: string;
}

/** Empty but real page: the prototype's page description plus an honest "comes in Phase N". */
export function PlaceholderPage({ description, icon, phase, what }: PlaceholderPageProps) {
  return (
    <>
      <div className="ph">
        <div className="tx">
          <p>{description}</p>
        </div>
      </div>
      <section className="card">
        <EmptyState icon={icon} title={`Coming in Phase ${phase}`}>
          {what}
        </EmptyState>
      </section>
    </>
  );
}
