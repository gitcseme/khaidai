"use client";

import { useEffect, useState } from "react";
import { formatTaka, mirrorDeviceToken, sendRound, type TableMenu } from "@khaidai/api-client";

type Cart = Record<string, number>;

type SendState = { kind: "idle" } | { kind: "sending" } | { kind: "sent" } | { kind: "failed" };

type TableOrderingProps = {
  tableKey: string;
  menu: TableMenu;
};

export function TableOrdering({ tableKey, menu }: TableOrderingProps) {
  const [cart, setCart] = useState<Cart>({});
  const [state, setState] = useState<SendState>({ kind: "idle" });

  // The id of a Round that hasn't been confirmed yet; reused on Retry so the kitchen gets it once.
  const [pendingRoundId, setPendingRoundId] = useState<string | null>(null);

  // Gives this phone its device token (httpOnly cookie) and mirrors it in local storage.
  useEffect(() => {
    mirrorDeviceToken().catch(() => {});
  }, []);

  const count = Object.values(cart).reduce((a, b) => a + b, 0);
  const total = menu.items.reduce((sum, i) => sum + i.pricePoisha * (cart[i.id] ?? 0), 0);

  const changeQuantity = (id: string, delta: number) => {
    setState({ kind: "idle" });
    setPendingRoundId(null);

    setCart((current) => {
      const next = { ...current, [id]: (current[id] ?? 0) + delta };
      if (next[id] <= 0) {
        delete next[id];
      }

      return next;
    });
  };

  const send = async () => {
    const roundId = pendingRoundId ?? crypto.randomUUID();
    setPendingRoundId(roundId);
    setState({ kind: "sending" });

    const lines = Object.entries(cart).map(([menuItemId, quantity]) => ({ menuItemId, quantity }));

    try {
      await sendRound(tableKey, roundId, lines);

      setCart({});
      setPendingRoundId(null);
      setState({ kind: "sent" });
    } catch {
      setState({ kind: "failed" });
    }
  };

  const sendLabel =
    state.kind === "sending"
      ? "Sending…"
      : state.kind === "failed"
        ? "Retry"
        : `Send Round to kitchen · ${count} · ${formatTaka(total)}`;

  return (
    <main>
      <header>
        <h1>{menu.restaurant}</h1>
        <p>Table {menu.table}</p>
      </header>

      {menu.items.map((item) => (
        <div className="item" key={item.id}>
          <div>
            <div>
              <b>{item.nameEn}</b>
            </div>
            {item.nameBn && <div className="bn">{item.nameBn}</div>}
            <div>{formatTaka(item.pricePoisha)}</div>
          </div>

          {cart[item.id] ? (
            <span className="qty">
              <button aria-label={`Remove one ${item.nameEn}`} onClick={() => changeQuantity(item.id, -1)}>
                −
              </button>
              {cart[item.id]}
              <button aria-label={`Add one more ${item.nameEn}`} onClick={() => changeQuantity(item.id, 1)}>
                +
              </button>
            </span>
          ) : (
            <button className="add" aria-label={`Add ${item.nameEn}`} onClick={() => changeQuantity(item.id, 1)}>
              + Add
            </button>
          )}
        </div>
      ))}

      <div className="cartbar">
        <div className="inner">
          {state.kind === "sent" && <div className="status sent">Round sent · Waiting for kitchen</div>}
          {state.kind === "failed" && <div className="status failed">Not sent. Check your connection and retry.</div>}

          <button className="send" disabled={count === 0 || state.kind === "sending"} onClick={send}>
            {sendLabel}
          </button>
        </div>
      </div>
    </main>
  );
}
