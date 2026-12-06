import { useEffect, useRef, useState, type PointerEvent, type ReactNode } from "react";

type SortableProps<T extends { id: string }> = {
  items: T[];
  /** What to call an item in the move buttons' labels, such as its name. */
  label: (item: T) => string;
  /** The ids in their new order, once a drag ends somewhere new or a move button is pressed. */
  onReorder: (ids: string[]) => void;
  /** One row: `handle` is the drag handle and move buttons, to put where the row wants them. */
  children: (item: T, handle: ReactNode) => ReactNode;
  className?: string;
};

/**
 * A list ordered by dragging a row's handle, with touch or mouse; ↑ and ↓ buttons do the same from the keyboard.
 * The new order shows at once and stays until the items come back changed.
 */
export function Sortable<T extends { id: string }>({ items, label, onReorder, children, className }: SortableProps<T>) {
  const [draft, setDraft] = useState<string[] | null>(null);
  const [dragging, setDragging] = useState<string | null>(null);
  const list = useRef<HTMLUListElement>(null);

  useEffect(() => setDraft(null), [items]);

  const ids = draft ?? items.map((item) => item.id);
  const byId = new Map(items.map((item) => [item.id, item]));
  const shown = ids.flatMap((id) => byId.get(id) ?? []);

  const moved = (order: string[], from: number, to: number) => {
    const next = [...order];
    const [id] = next.splice(from, 1);
    next.splice(to, 0, id);

    return next;
  };

  const commit = (order: string[]) => {
    setDraft(order);
    if (order.join() !== items.map((item) => item.id).join()) {
      onReorder(order);
    }
  };

  const startDrag = (id: string) => (e: PointerEvent<HTMLElement>) => {
    e.currentTarget.setPointerCapture(e.pointerId);
    setDragging(id);
    setDraft(ids);
  };

  // The dragged row takes the place of whichever row the pointer is over.
  const drag = (e: PointerEvent<HTMLElement>) => {
    if (!dragging || !list.current) {
      return;
    }

    const rows = [...list.current.children];
    const over = rows.findIndex((row) => {
      const box = row.getBoundingClientRect();
      return e.clientY >= box.top && e.clientY < box.bottom;
    });
    const from = ids.indexOf(dragging);

    if (over !== -1 && over !== from) {
      setDraft(moved(ids, from, over));
    }
  };

  const endDrag = () => {
    if (dragging) {
      setDragging(null);
      commit(ids);
    }
  };

  return (
    <ul ref={list} className={`sortable ${className ?? ""}`}>
      {shown.map((item, index) => {
        const handle = (
          <span className="handle">
            <span
              className="grip"
              role="img"
              aria-label={`Drag ${label(item)}`}
              onPointerDown={startDrag(item.id)}
              onPointerMove={drag}
              onPointerUp={endDrag}
              onPointerCancel={endDrag}
            >
              ⠿
            </span>
            <button
              type="button"
              className="link"
              aria-label={`Move ${label(item)} up`}
              disabled={index === 0}
              onClick={() => commit(moved(ids, index, index - 1))}
            >
              ↑
            </button>
            <button
              type="button"
              className="link"
              aria-label={`Move ${label(item)} down`}
              disabled={index === shown.length - 1}
              onClick={() => commit(moved(ids, index, index + 1))}
            >
              ↓
            </button>
          </span>
        );

        return (
          <li key={item.id} className={item.id === dragging ? "dragging" : undefined}>
            {children(item, handle)}
          </li>
        );
      })}
    </ul>
  );
}
