import { useEffect, useState } from "react";

/** Something shown for a while, such as a notice: set it, and it goes by itself `ms` later; a new one starts again. */
export function useForAWhile<T>(ms: number): [T | null, (shown: T | null) => void] {
  const [shown, setShown] = useState<T | null>(null);

  useEffect(() => {
    if (shown === null) {
      return;
    }

    const hide = setTimeout(() => setShown(null), ms);

    return () => clearTimeout(hide);
  }, [shown, ms]);

  return [shown, setShown];
}
