/** A shape the browser crops a photo to, and the widest it sends it. */
export type PhotoShape = { aspect: number; maxWidth: number };

/** Every Menu photo: 4:3, like the sizes Khaidai makes of it, at most 1440 wide. */
export const MENU_PHOTO: PhotoShape = { aspect: 4 / 3, maxWidth: 1440 };

/** A Restaurant's logo: square, at most 512 wide. */
export const LOGO_PHOTO: PhotoShape = { aspect: 1, maxWidth: 512 };

/** A Restaurant's cover photo: the 1200 × 630 shape link previews show, at most 1600 wide. */
export const COVER_PHOTO: PhotoShape = { aspect: 1200 / 630, maxWidth: 1600 };

/** How much the browser compresses a photo: enough for every size Khaidai makes, and quick to upload on a phone. */
const QUALITY = 0.85;

/**
 * A photo from the phone's camera or gallery, ready to upload: cropped around its centre to `shape`, scaled down to
 * its widest, and compressed as JPEG. Null when the browser can't read the file as an image.
 */
export async function photoForUpload(file: Blob, shape: PhotoShape = MENU_PHOTO): Promise<Blob | null> {
  let image: ImageBitmap;
  try {
    // The browser turns a phone photo upright, by its EXIF orientation, as it decodes it.
    image = await createImageBitmap(file, { imageOrientation: "from-image" });
  } catch {
    return null;
  }

  const crop =
    image.width / image.height > shape.aspect
      ? { width: image.height * shape.aspect, height: image.height }
      : { width: image.width, height: image.width / shape.aspect };
  const scale = Math.min(1, shape.maxWidth / crop.width);

  const canvas = document.createElement("canvas");
  canvas.width = Math.round(crop.width * scale);
  canvas.height = Math.round(crop.height * scale);
  canvas
    .getContext("2d")!
    .drawImage(
      image,
      (image.width - crop.width) / 2,
      (image.height - crop.height) / 2,
      crop.width,
      crop.height,
      0,
      0,
      canvas.width,
      canvas.height,
    );
  image.close();

  return new Promise((resolve) => canvas.toBlob(resolve, "image/jpeg", QUALITY));
}
