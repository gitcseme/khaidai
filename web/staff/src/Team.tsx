import { useCallback, useEffect, useState, type FormEvent } from "react";
import {
  addStaff,
  ApiError,
  changeRoles,
  clearPin,
  deactivate,
  getTeam,
  reactivate,
  type StaffMe,
  type StaffRole,
  type TeamMember,
} from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";

const ALL_ROLES: StaffRole[] = ["Kitchen", "Waiter", "Cashier", "Manager", "Owner"];
const STAFF_ROLES: StaffRole[] = ["Kitchen", "Waiter", "Cashier"];

const isManagerOrOwner = (roles: StaffRole[]) => roles.includes("Manager") || roles.includes("Owner");

const time = (iso: string) => new Date(iso).toLocaleString([], { dateStyle: "medium", timeStyle: "short" });

/**
 * The Team screen at /team, for Managers and Owners (the Role table): Managers manage Kitchen, Waiter and
 * Cashier Staff; only Owners manage Managers and Owners. The server checks every action again.
 */
export function Team({ me, onSignedOut }: { me: StaffMe; onSignedOut: () => void }) {
  // undefined: still loading; null: this Staff member may not see the team.
  const [members, setMembers] = useState<TeamMember[] | null | undefined>(undefined);
  const isOwner = me.roles.includes("Owner");
  const assignable = isOwner ? ALL_ROLES : STAFF_ROLES;

  const load = useCallback(async () => {
    try {
      setMembers(await getTeam());
    } catch (e) {
      if (e instanceof ApiError && e.status === 401) {
        onSignedOut();
      } else if (e instanceof ApiError && e.status === 403) {
        setMembers(null);
      } else {
        throw e;
      }
    }
  }, [onSignedOut]);

  useEffect(() => {
    void load();
  }, [load]);

  if (members === undefined) {
    return <p className="empty">Loading the team…</p>;
  }

  if (members === null) {
    return <p className="empty">Only Managers and Owners manage the team.</p>;
  }

  return (
    <main className="team">
      <h1>Team</h1>

      <AddStaff assignable={assignable} onAdded={load} />

      <ul className="members">
        {members.map((member) => (
          <Member
            key={member.id}
            member={member}
            canManage={isOwner || !isManagerOrOwner(member.roles)}
            assignable={assignable}
            onChanged={load}
          />
        ))}
      </ul>
    </main>
  );
}

function AddStaff({ assignable, onAdded }: { assignable: StaffRole[]; onAdded: () => Promise<void> }) {
  const [name, setName] = useState("");
  const [phone, setPhone] = useState("");
  const [roles, setRoles] = useState<StaffRole[]>([]);
  const [added, setAdded] = useState<string | null>(null);
  const { error, busy, run } = useSubmit();

  const submit = (e: FormEvent) =>
    run(e, async () => {
      const member = await addStaff(name, phone, roles);
      setAdded(`${member.name} can choose a PIN in the Staff app within 24 hours, with phone number ${member.phone}.`);
      setName("");
      setPhone("");
      setRoles([]);
      await onAdded();
    });

  return (
    <section className="panel">
      <h2>Add Staff</h2>

      <form onSubmit={submit}>
        <Field label="Name">
          <input required value={name} onChange={(e) => setName(e.target.value)} />
        </Field>

        <Field label="Mobile number">
          <input type="tel" required value={phone} onChange={(e) => setPhone(e.target.value)} />
        </Field>

        <RolePicker label="Roles" assignable={assignable} roles={roles} onChange={setRoles} />

        <Problem error={error} />

        <button type="submit" disabled={busy || roles.length === 0}>
          Add
        </button>
      </form>

      {added && (
        <p className="done" role="status">
          {added}
        </p>
      )}
    </section>
  );
}

function Member({
  member,
  canManage,
  assignable,
  onChanged,
}: {
  member: TeamMember;
  canManage: boolean;
  assignable: StaffRole[];
  onChanged: () => Promise<void>;
}) {
  const [editing, setEditing] = useState(false);
  const [roles, setRoles] = useState<StaffRole[]>(member.roles);
  const { error, busy, run } = useSubmit();

  const act = (action: () => Promise<unknown>) => (e: FormEvent) =>
    run(e, async () => {
      await action();
      setEditing(false);
      await onChanged();
    });

  return (
    <li className={member.active ? "member" : "member inactive"} data-testid="team-member">
      <div className="head">
        <strong>{member.name}</strong>
        <span>{member.phone}</span>
      </div>
      <div>{member.roles.join(", ")}</div>
      <Status member={member} />

      {canManage && (
        <form className="actions" onSubmit={act(() => changeRoles(member.id, roles))}>
          {editing ? (
            <>
              <RolePicker label={`Roles for ${member.name}`} assignable={assignable} roles={roles} onChange={setRoles} />
              <button type="submit" disabled={busy || roles.length === 0}>
                Save Roles
              </button>
              <button type="button" className="link" onClick={() => setEditing(false)}>
                Cancel
              </button>
            </>
          ) : (
            <>
              {member.active && (
                <button
                  type="button"
                  className="link"
                  onClick={() => {
                    setRoles(member.roles);
                    setEditing(true);
                  }}
                >
                  Change Roles
                </button>
              )}
              {member.active && (
                <button type="button" className="link" disabled={busy} onClick={act(() => clearPin(member.id))}>
                  Clear PIN
                </button>
              )}
              {member.active ? (
                <button type="button" className="link danger" disabled={busy} onClick={act(() => deactivate(member.id))}>
                  Deactivate
                </button>
              ) : (
                <button type="button" className="link" disabled={busy} onClick={act(() => reactivate(member.id))}>
                  Reactivate
                </button>
              )}
            </>
          )}
        </form>
      )}

      <Problem error={error} />
    </li>
  );
}

/** What a Manager needs to know at a glance: removed, waiting for a PIN, or locked out. */
function Status({ member }: { member: TeamMember }) {
  if (!member.active) {
    return <div className="status">Deactivated</div>;
  }

  if (member.lockedUntilPinCleared) {
    return <div className="status alert">Locked out: clear the PIN to let them in</div>;
  }

  if (member.lockedUntil) {
    return <div className="status alert">Locked out until {time(member.lockedUntil)}</div>;
  }

  if (member.pin === "Waiting" && member.claimableUntil) {
    return <div className="status">Chooses a PIN by {time(member.claimableUntil)}</div>;
  }

  if (member.pin === "Expired") {
    return <div className="status alert">Didn't choose a PIN in time: clear the PIN again</div>;
  }

  return null;
}

function RolePicker({
  label,
  assignable,
  roles,
  onChange,
}: {
  label: string;
  assignable: StaffRole[];
  roles: StaffRole[];
  onChange: (roles: StaffRole[]) => void;
}) {
  const toggle = (role: StaffRole) =>
    onChange(roles.includes(role) ? roles.filter((r) => r !== role) : ALL_ROLES.filter((r) => r === role || roles.includes(r)));

  return (
    <fieldset className="roles">
      <legend>{label}</legend>
      {assignable.map((role) => (
        <label key={role}>
          <input type="checkbox" checked={roles.includes(role)} onChange={() => toggle(role)} />
          {role}
        </label>
      ))}
    </fieldset>
  );
}
