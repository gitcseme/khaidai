import { useState } from "react";
import { stepUp, VOID_REASONS, voidItem, type KitchenLine, type Outcome, type VoidReason } from "@khaidai/api-client";
import { Problem, useSubmit } from "./forms";

/** A Void reason in words, as the fixed list names it. */
export const voidReasonLabel = (reason: VoidReason | null) => VOID_REASONS.find((v) => v.reason === reason)?.label ?? "";

/**
 * Asks why and for the PIN again, as for every Void, then Voids with `onVoid`. `what` names what goes, on the
 * button: "Void Round", "Void Borhani".
 */
export function VoidForm({
  what,
  onVoid,
  onDone,
}: {
  what: string;
  onVoid: (reason: VoidReason) => Promise<Outcome<void>>;
  onDone: (voided: boolean) => void | Promise<void>;
}) {
  const { error, busy, submit } = useSubmit();
  const [reason, setReason] = useState<VoidReason | "">("");
  const [pin, setPin] = useState("");

  return (
    <form
      className="void"
      onSubmit={(e) =>
        void submit(
          e,
          async () => {
            const steppedUp = await stepUp(pin);

            return steppedUp.kind === "ok" && reason ? onVoid(reason) : steppedUp;
          },
          () => onDone(true),
        )
      }
    >
      <label>
        Reason
        <select value={reason} required onChange={(e) => setReason(e.target.value as VoidReason)}>
          <option value="">Pick a reason…</option>
          {VOID_REASONS.map((v) => (
            <option key={v.reason} value={v.reason}>
              {v.label}
            </option>
          ))}
        </select>
      </label>
      <label>
        Your PIN
        <input
          type="password"
          inputMode="numeric"
          autoComplete="off"
          maxLength={4}
          value={pin}
          required
          onChange={(e) => setPin(e.target.value)}
        />
      </label>
      <Problem error={error} />
      <div className="actions">
        <button type="submit" className="danger" disabled={busy}>
          {what}
        </button>
        <button type="button" className="link" onClick={() => void onDone(false)}>
          Keep it
        </button>
      </div>
    </form>
  );
}

/**
 * The lines of a sent Round as Staff see them: a Voided item crossed out with its reason; the others, when
 * `canVoid`, each with Void (a reason and the PIN again).
 */
export function SentLines({
  roundId,
  lines,
  canVoid,
  reload,
}: {
  roundId: string;
  lines: KitchenLine[];
  canVoid: boolean;
  reload: () => Promise<void>;
}) {
  const [voiding, setVoiding] = useState<string | null>(null);

  return lines.map((l) => (
    <div key={l.id} className={l.voidReason ? "line voided" : "line"} data-testid="sent-line">
      <span className="what">
        {l.voidReason ? <s>{l.quantity}× {l.name}</s> : `${l.quantity}× ${l.name}`}
        {l.voidReason && <em> · Voided: {voidReasonLabel(l.voidReason)}</em>}
      </span>
      {l.options.length > 0 && <div className="options">{l.options.join(" · ")}</div>}
      {l.note && <div className="note">“{l.note}”</div>}
      {canVoid && !l.voidReason && voiding !== l.id && (
        <button type="button" className="link danger" aria-label={`Void ${l.name}`} onClick={() => setVoiding(l.id)}>
          Void
        </button>
      )}
      {voiding === l.id && (
        <VoidForm
          what={`Void ${l.name}`}
          onVoid={(reason) => voidItem(roundId, l.id, reason)}
          onDone={async (voided) => {
            setVoiding(null);
            if (voided) {
              await reload();
            }
          }}
        />
      )}
    </div>
  ));
}

/** Who sent a Round, as Staff read it: "by Asha", or "by Rina (Staff)" for a Round sent for the Guests. */
export const sentBy = (round: { by: string; byStaff: boolean }) => `by ${round.by}${round.byStaff ? " (Staff)" : ""}`;
