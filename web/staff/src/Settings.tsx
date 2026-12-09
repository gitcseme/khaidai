import { useState } from "react";
import { changeSettings, getSettings, type RestaurantSettings } from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";
import { Loaded, useScreenData } from "./outcomes";

/** The Settings screen at /settings, for Managers and Owners: when the server raises things on the Alerts screen. */
export function Settings() {
  const { state, reload } = useScreenData(getSettings);

  return (
    <main className="settings">
      <h1>Settings</h1>
      <Loaded state={state} loading="Loading the settings…">
        {(settings) => <SettingsForm settings={settings} onSaved={reload} />}
      </Loaded>
    </main>
  );
}

function SettingsForm({ settings, onSaved }: { settings: RestaurantSettings; onSaved: () => Promise<void> }) {
  const [escalation, setEscalation] = useState(String(settings.escalationMinutes));
  const [idleLimit, setIdleLimit] = useState(String(settings.idleLimitHours));
  const [saved, setSaved] = useState(false);
  const { error, busy, submit } = useSubmit();

  return (
    <form
      className="panel"
      onSubmit={(e) =>
        void submit(
          e,
          () => {
            setSaved(false);

            return changeSettings({ escalationMinutes: Number(escalation), idleLimitHours: Number(idleLimit) });
          },
          async () => {
            setSaved(true);
            await onSaved();
          },
        )
      }
    >
      <Field label="Escalation time (minutes): a Round not Accepted by then is raised on the Alerts screen">
        <input type="number" inputMode="numeric" min={1} max={30} required value={escalation} onChange={(e) => setEscalation(e.target.value)} />
      </Field>
      <Field label="Idle limit (hours): an Order with no new Round for longer is flagged Idle">
        <input type="number" inputMode="numeric" min={1} max={24} required value={idleLimit} onChange={(e) => setIdleLimit(e.target.value)} />
      </Field>
      <Problem error={error} />
      {saved && (
        <p className="done" role="status">
          Saved
        </p>
      )}
      <button type="submit" disabled={busy}>
        Save settings
      </button>
    </form>
  );
}
