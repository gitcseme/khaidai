/** The shape every Menu photo has: 4:3, like the sizes Khaidai makes of it. */
const ASPECT = 4 / 3;

/** The largest photo the browser sends: enough for every size Khaidai makes, and quick to upload on a phone. */
const UPLOAD = { width: 1440, quality: 0.85 };

/**
 * A photo from the phone's camera or gallery, ready to upload: cropped around its centre to the Menu's fixed 4:3
 * shape, scaled down to at most 1440 × 1080, and compressed as JPEG. Null when the browser can't read the file as
 * an image.
 */
export async function photoForUpload(file: Blob): Promise<Blob | null> {
  let image: ImageBitmap;
  try {
    // The browser turns a phone photo upright, by its EXIF orientation, as it decodes it.
    image = await createImageBitmap(file, { imageOrientation: "from-image" });
  } catch {
    return null;
  }

  const crop =
    image.width / image.height > ASPECT
      ? { width: image.height * ASPECT, height: image.height }
      : { width: image.width, height: image.width / ASPECT };
  const scale = Math.min(1, UPLOAD.width / crop.width);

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

  return new Promise((resolve) => canvas.toBlob(resolve, "image/jpeg", UPLOAD.quality));
}
