import { useCallback, useEffect, useRef, useState } from "react";

/** How often something waiting for Staff rings again, until someone takes it on. */
export const RING_EVERY_MS = 2500;

/**
 * A screen's ring: browsers play no sound until a tap unlocks it, so `unlock` must run from one. `blocked` says, once
 * the screen asked for sound, that the browser still holds it back.
 */
export function useSound() {
  const [unlocked, setUnlocked] = useState(false);
  const [blocked, setBlocked] = useState(false);
  const audio = useRef<AudioContext | null>(null);

  /** Turns sound on; only a tap may do it the first time. */
  const unlock = useCallback(async () => {
    audio.current ??= new AudioContext();
    try {
      await audio.current.resume();
    } catch {
      // Still blocked: the heartbeat says so.
    }
    setUnlocked(true);
    setBlocked(audio.current.state !== "running");
  }, []);

  // The heartbeat: the browser may suspend sound again, such as when the device sleeps.
  useEffect(() => {
    if (!unlocked) {
      return;
    }

    const check = () => setBlocked(audio.current?.state !== "running");
    const timer = setInterval(check, 2000);

    return () => clearInterval(timer);
  }, [unlocked]);

  const ring = useCallback(() => beep(audio.current), []);

  return { unlocked, blocked, unlock, ring };
}

/** Rings now and every {@link RING_EVERY_MS} while `ringing`, until it stops. */
export function useRinging(ringing: boolean, ring: () => void) {
  useEffect(() => {
    if (!ringing) {
      return;
    }

    ring();
    const timer = setInterval(ring, RING_EVERY_MS);

    return () => clearInterval(timer);
  }, [ringing, ring]);
}

/**
 * Kitchen mode on the wall tablet: "Start shift" goes full screen, unlocks sound (browsers play none until a tap)
 * and keeps the screen awake. A heartbeat watches that it stays that way, so the screen can say loudly when the
 * device is offline or sound is blocked.
 */
export function useShift() {
  const [started, setStarted] = useState(false);
  const [networkUp, setNetworkUp] = useState(() => navigator.onLine);
  const sound = useSound();
  const wakeLock = useRef<WakeLockSentinel | null>(null);

  const keepAwake = useCallback(async () => {
    try {
      wakeLock.current = (await navigator.wakeLock?.request("screen")) ?? null;
    } catch {
      // Refused (low battery, or the page is hidden): tried again when the page is shown.
    }
  }, []);

  const { unlock, ring } = sound;
  const start = useCallback(async () => {
    setStarted(true);
    await Promise.all([document.documentElement.requestFullscreen?.().catch(() => {}), unlock(), keepAwake()]);
    ring();
  }, [unlock, keepAwake, ring]);

  // A wake lock ends when the page is hidden; take it again when the page comes back.
  useEffect(() => {
    if (!started) {
      return;
    }

    const shown = () => document.visibilityState === "visible" && void keepAwake();
    document.addEventListener("visibilitychange", shown);

    return () => document.removeEventListener("visibilitychange", shown);
  }, [started, keepAwake]);

  // The heartbeat on the network.
  useEffect(() => {
    const check = () => setNetworkUp(navigator.onLine);
    const timer = setInterval(check, 2000);
    window.addEventListener("online", check);
    window.addEventListener("offline", check);

    return () => {
      clearInterval(timer);
      window.removeEventListener("online", check);
      window.removeEventListener("offline", check);
    };
  }, []);

  return { started, start, soundBlocked: started && sound.blocked, unlockSound: unlock, networkUp, ring };
}

/** A short, loud two-tone ring: cuts through a busy restaurant without needing a sound file. */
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
