import { useCallback, useEffect, useRef, useState } from "react";

/**
 * Kitchen mode on the wall tablet: "Start shift" goes full screen, unlocks sound (browsers play none until a tap)
 * and keeps the screen awake. A heartbeat watches that it stays that way, so the screen can say loudly when the
 * device is offline or sound is blocked.
 */
export function useShift() {
  const [started, setStarted] = useState(false);
  const [soundBlocked, setSoundBlocked] = useState(false);
  const [networkUp, setNetworkUp] = useState(() => navigator.onLine);
  const audio = useRef<AudioContext | null>(null);
  const wakeLock = useRef<WakeLockSentinel | null>(null);

  const keepAwake = useCallback(async () => {
    try {
      wakeLock.current = (await navigator.wakeLock?.request("screen")) ?? null;
    } catch {
      // Refused (low battery, or the page is hidden): tried again when the page is shown.
    }
  }, []);

  /** Turns sound on; only a tap may do it the first time. */
  const unlockSound = useCallback(async () => {
    audio.current ??= new AudioContext();
    try {
      await audio.current.resume();
    } catch {
      // Still blocked: the heartbeat says so.
    }
    setSoundBlocked(audio.current.state !== "running");
  }, []);

  const start = useCallback(async () => {
    setStarted(true);
    await Promise.all([
      document.documentElement.requestFullscreen?.().catch(() => {}),
      unlockSound(),
      keepAwake(),
    ]);
    beep(audio.current);
  }, [unlockSound, keepAwake]);

  // A wake lock ends when the page is hidden; take it again when the page comes back.
  useEffect(() => {
    if (!started) {
      return;
    }

    const shown = () => document.visibilityState === "visible" && void keepAwake();
    document.addEventListener("visibilitychange", shown);

    return () => document.removeEventListener("visibilitychange", shown);
  }, [started, keepAwake]);

  // The heartbeat.
  useEffect(() => {
    const check = () => {
      setNetworkUp(navigator.onLine);
      setSoundBlocked(started && audio.current?.state !== "running");
    };
    check();
    const timer = setInterval(check, 2000);
    window.addEventListener("online", check);
    window.addEventListener("offline", check);

    return () => {
      clearInterval(timer);
      window.removeEventListener("online", check);
      window.removeEventListener("offline", check);
    };
  }, [started]);

  const ring = useCallback(() => beep(audio.current), []);

  return { started, start, soundBlocked, unlockSound, networkUp, ring };
}

/** A short, loud two-tone ring: cuts through a busy kitchen without needing a sound file. */
function beep(audio: AudioContext | null) {
  if (!audio || audio.state !== "running") {
    return;
  }

  const gain = audio.createGain();
  gain.gain.value = 0.6;
  gain.connect(audio.destination);

  [880, 1175].forEach((frequency, i) => {
    const tone = audio.createOscillator();
    tone.type = "square";
    tone.frequency.value = frequency;
    tone.connect(gain);
    tone.start(audio.currentTime + i * 0.18);
    tone.stop(audio.currentTime + i * 0.18 + 0.15);
  });
}
