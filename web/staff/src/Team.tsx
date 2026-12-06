import { useState, type FormEvent } from "react";
import {
  addStaff,
  changeRoles,
  clearPin,
  deactivate,
  getTeam,
  reactivate,
  type Outcome,
  type StaffMe,
  type StaffRole,
  type TeamMember,
} from "@khaidai/api-client";
import { Field, Problem, useSubmit } from "./forms";
import { Loaded, useScreenData } from "./outcomes";

const time = (iso: string) => new Date(iso).toLocaleString([], { dateStyle: "medium", timeStyle: "short" });

/**
 * The Team screen at /team. Which Roles this Staff member may give, and whom they may manage, is the server's to
 * say (`me.manageableRoles`, `member.canManage`); the server checks every action again.
 */
export function Team({ me }: { me: StaffMe }) {
  const { state, reload } = useScreenData(getTeam);
  const assignable = me.manageableRoles;

  return (
    <Loaded state={state} loading="Loading the team…">
      {(members) => (
        <main className="team">
          <h1>Team</h1>

          <AddStaff assignable={assignable} onAdded={reload} />

          <ul className="members">
            {members.map((member) => (
              <Member key={member.id} member={member} assignable={assignable} onChanged={reload} />
            ))}
          </ul>
        </main>
      )}
    </Loaded>
  );
}

function AddStaff({ assignable, onAdded }: { assignable: StaffRole[]; onAdded: () => Promise<void> }) {
  const [name, setName] = useState("");
  const [phone, setPhone] = useState("");
  const [roles, setRoles] = useState<StaffRole[]>([]);
  const [added, setAdded] = useState<string | null>(null);
  const { error, busy, submit } = useSubmit();

  const add = (e: FormEvent) =>
    submit(
      e,
      () => addStaff(name, phone, roles),
      async (member) => {
        setAdded(`${member.name} can choose a PIN in the Staff app within 24 hours, with phone number ${member.phone}.`);
        setName("");
        setPhone("");
        setRoles([]);
        await onAdded();
      },
    );

  return (
    <section className="panel">
      <h2>Add Staff</h2>

      <form onSubmit={add}>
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
  assignable,
  onChanged,
}: {
  member: TeamMember;
  assignable: StaffRole[];
  onChanged: () => Promise<void>;
}) {
  const [editing, setEditing] = useState(false);
  const [roles, setRoles] = useState<StaffRole[]>(member.roles);
  const { error, busy, submit } = useSubmit();

  const act = (action: () => Promise<Outcome<TeamMember>>) => (e: FormEvent) =>
    submit(e, action, async () => {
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

      {member.canManage && (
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
    onChange(roles.includes(role) ? roles.filter((r) => r !== role) : [...roles, role]);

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
