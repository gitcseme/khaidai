import { MOST_VIDEO_SECONDS } from "@khaidai/api-client";
import type { FFmpeg } from "@ffmpeg/ffmpeg";

/**
 * How long the video in this file lasts, as the browser reads it; null when the browser can't read it as a video.
 * Phones record MP4 (Android) or MOV (iPhone), which phone browsers read.
 */
export function videoLength(file: Blob): Promise<number | null> {
  return new Promise((resolve) => {
    const video = document.createElement("video");
    const url = URL.createObjectURL(file);
    const done = (seconds: number | null) => {
      URL.revokeObjectURL(url);
      video.removeAttribute("src");
      resolve(seconds);
    };

    video.preload = "metadata";
    video.muted = true;
    video.onloadedmetadata = () => done(Number.isFinite(video.duration) ? video.duration : null);
    video.onerror = () => done(null);
    video.src = url;
  });
}

/** The trimmer: ffmpeg compiled to WebAssembly, about 30 MB, fetched the first time a video needs trimming. */
let trimmer: Promise<FFmpeg> | null = null;

function loadTrimmer(): Promise<FFmpeg> {
  trimmer ??= (async () => {
    const [{ FFmpeg }, { default: coreURL }, { default: wasmURL }] = await Promise.all([
      import("@ffmpeg/ffmpeg"),
      import("@ffmpeg/core?url"),
      import("@ffmpeg/core/wasm?url"),
    ]);
    const ffmpeg = new FFmpeg();
    await ffmpeg.load({ coreURL, wasmURL });

    return ffmpeg;
  })().catch((e: unknown) => {
    trimmer = null; // a dropped connection shouldn't break every later try
    throw e;
  });

  return trimmer;
}

/** The types Khaidai takes a video as, by the extension a phone gives its file. */
const TYPES_BY_EXTENSION: Record<string, string> = { mp4: "video/mp4", m4v: "video/mp4", mov: "video/quicktime", webm: "video/webm" };

/**
 * The file typed as Khaidai takes it: some phones' galleries hand the browser a video with no type, so its
 * extension says what it is. A type Khaidai doesn't take stays, and the server says so.
 */
export function typedVideo(file: File): Blob {
  const extension = file.name.split(".").pop()?.toLowerCase() ?? "";
  const type = TYPES_BY_EXTENSION[extension];

  return file.type === "" && type ? new Blob([file], { type }) : file;
}

/**
 * The 15 seconds of the video from `startSeconds`, cut without re-encoding, so it takes seconds even on a phone. The
 * cut starts at the keyframe before `startSeconds`, which can make it a second or two longer; then it is cut again,
 * shorter by as much. The worker makes the sizes Guests see from it. Null when the file can't be cut.
 */
export async function trimmedVideo(file: File, startSeconds: number): Promise<Blob | null> {
  const ffmpeg = await loadTrimmer();

  // MOV and MP4 hold the same streams; WebM's VP8 and VP9 stay in WebM.
  const webm = typedVideo(file).type === "video/webm";
  const [input, output, type] = webm ? ["in.webm", "out.webm", "video/webm"] : ["in.mp4", "out.mp4", "video/mp4"];

  const cut = async (seconds: number): Promise<Blob | null> => {
    const exit = await ffmpeg.exec([
      "-ss", startSeconds.toFixed(3),
      "-i", input,
      "-t", seconds.toFixed(3),
      "-map", "0:v:0", "-map", "0:a:0?",
      "-c", "copy",
      "-avoid_negative_ts", "make_zero",
      "-y", output,
    ]);
    if (exit !== 0) {
      return null;
    }

    const trimmed = await ffmpeg.readFile(output);
    return typeof trimmed === "string" ? null : new Blob([trimmed.slice()], { type });
  };

  await ffmpeg.writeFile(input, new Uint8Array(await file.arrayBuffer()));
  try {
    const first = await cut(MOST_VIDEO_SECONDS);
    const length = first && (await videoLength(first));
    if (!first || length === null || length <= MOST_VIDEO_SECONDS + 0.5) {
      return first;
    }

    return await cut(MOST_VIDEO_SECONDS - (length - MOST_VIDEO_SECONDS));
  } catch {
    return null;
  } finally {
    await ffmpeg.deleteFile(input).catch(() => {});
    await ffmpeg.deleteFile(output).catch(() => {});
  }
}
