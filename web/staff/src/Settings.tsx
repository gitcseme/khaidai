import { useState } from "react";
import {
  changeBillSettings,
  changeSettings,
  getBillSettings,
  getSettings,
  MAX_SERVICE_CHARGE_PERCENT,
  VAT_RATES,
  type BillSettings,
  type RestaurantSettings,
} from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";
import { Loaded, useScreenData } from "./outcomes";
import { ProfileSettings } from "./Profile";

/**
 * The Settings screen at /settings, for Managers and Owners: Go live and the profile Guests read, when the server
 * raises things on the Alerts screen, and how Bills are worked out.
 */
export function Settings() {
  const { state, reload } = useScreenData(getSettings);
  const bill = useScreenData(getBillSettings);

  return (
    <main className="settings">
      <h1>Settings</h1>
      <ProfileSettings />

      <h2>Alerts</h2>
      <Loaded state={state} loading="Loading the settings…">
        {(settings) => <SettingsForm settings={settings} onSaved={reload} />}
      </Loaded>

      <h2>Bill</h2>
      <Loaded state={bill.state} loading="Loading the Bill settings…">
        {(settings) => <BillForm settings={settings} onSaved={bill.reload} />}
      </Loaded>
    </main>
  );
}

/**
 * The VAT rate, whether Menu prices include VAT, and the service charge, which every Bill shows as its own lines; and
 * the Restaurant's BIN, which its paid Bills carry.
 */
function BillForm({ settings, onSaved }: { settings: BillSettings; onSaved: () => Promise<void> }) {
  const [vat, setVat] = useState(String(settings.vatPercent));
  const [included, setIncluded] = useState(settings.pricesIncludeVat);
  const [serviceCharge, setServiceCharge] = useState(String(settings.serviceChargePercent));
  const [bin, setBin] = useState(settings.bin ?? "");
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

            return changeBillSettings({
              vatPercent: Number(vat),
              pricesIncludeVat: included,
              serviceChargePercent: Number(serviceCharge),
              bin: bin.trim() || null,
            });
          },
          async () => {
            setSaved(true);
            await onSaved();
          },
        )
      }
    >
      <Field label="VAT rate">
        <select value={vat} onChange={(e) => setVat(e.target.value)}>
          {VAT_RATES.map((rate) => (
            <option key={rate} value={rate}>
              {rate === 0 ? "None" : `${rate}%`}
            </option>
          ))}
        </select>
      </Field>
      <label className="check">
        <input type="checkbox" checked={included} onChange={(e) => setIncluded(e.target.checked)} />
        Menu prices include VAT: the Bill shows the VAT inside them instead of adding it
      </label>
      <Field label="Service charge (%) of the subtotal">
        <input
          type="number"
          inputMode="numeric"
          min={0}
          max={MAX_SERVICE_CHARGE_PERCENT}
          required
          value={serviceCharge}
          onChange={(e) => setServiceCharge(e.target.value)}
        />
      </Field>
      <Field label="Restaurant BIN, printed on paid Bills (9 or 13 digits)">
        <input inputMode="numeric" pattern="[0-9]{9}([0-9]{4})?" value={bin} onChange={(e) => setBin(e.target.value)} />
      </Field>
      <Problem error={error} />
      {saved && (
        <p className="done" role="status">
          Bill settings saved
        </p>
      )}
      <button type="submit" disabled={busy}>
        Save Bill settings
      </button>
    </form>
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
