// Reads the current presentation locally, only when Office truncated an older custom property.
import { t } from "../i18n";

export interface ModelCodec {
  IsDocumentModel(payload: string, unitId: string, type: string): boolean;
  RecoverDocumentModel(file: Uint8Array, mirrorId: string, unitId: string, type: string, liveParts: string): string;
}

const maxFileSize = 64 * 1024 * 1024;

function officeResult<T>(start: (callback: (result: Office.AsyncResult<T>) => void) => void): Promise<T> {
  return new Promise((resolve, reject) => start(result => result.status === Office.AsyncResultStatus.Succeeded
    ? resolve(result.value) : reject(new Error(result.error.message))));
}

/** Office returns a read-only snapshot. Release its handle even if a slice fails or the size limit is exceeded. */
export async function currentPresentation(): Promise<Uint8Array> {
  const doc = typeof Office === "undefined" ? undefined : Office.context.document;
  if (!doc?.getFileAsync) throw new Error(t("office.snapshotUnavailable"));
  const sliceSize = Office.context.platform === Office.PlatformType.iOS ? 64 * 1024 : 4 * 1024 * 1024;
  const file = await officeResult<Office.File>(cb => doc.getFileAsync(Office.FileType.Compressed, { sliceSize }, cb));
  try {
    if (!Number.isSafeInteger(file.size) || file.size <= 0 || file.size > maxFileSize)
      throw new Error(t("office.snapshotSize"));
    if (!Number.isSafeInteger(file.sliceCount) || file.sliceCount < 1 || file.sliceCount > file.size)
      throw new Error(t("office.snapshotIncomplete"));
    const bytes = new Uint8Array(file.size);
    let offset = 0;
    for (let i = 0; i < file.sliceCount; i++) {
      const slice = await officeResult<Office.Slice>(cb => file.getSliceAsync(i, cb));
      if (slice.index !== i || !Number.isSafeInteger(slice.size) || slice.size <= 0 ||
        slice.size !== slice.data?.length || offset + slice.size > bytes.length)
        throw new Error(t("office.snapshotIncomplete"));
      bytes.set(slice.data, offset);
      offset += slice.size;
    }
    if (offset !== bytes.length) throw new Error(t("office.snapshotIncomplete"));
    return bytes;
  } finally {
    await officeResult<void>(cb => file.closeAsync(cb));
  }
}

/** Keep one snapshot per selection/slide read. It must never outlive that operation or be reused in another file. */
export class UnitModelReader {
  private snapshot?: Promise<Uint8Array>;

  constructor(private readonly codec?: ModelCodec, private readonly readFile = currentPresentation) {}

  async read(id: string, type: string, key: string, shapeTag?: string, parts?: string[], presentationTag?: string): Promise<string | undefined> {
    const candidates = [shapeTag, parts?.join(""), presentationTag].filter((s): s is string => !!s);
    if (!this.codec) return candidates[0];
    for (const model of new Set(candidates))
      if (this.codec.IsDocumentModel(model, id, type)) return model;
    const error = t("office.modelUnreadable", id);
    if (parts?.some(p => p.length === 255)) {
      try {
        this.snapshot ??= this.readFile();
        const model = this.codec.RecoverDocumentModel(await this.snapshot, key, id, type, JSON.stringify(parts));
        if (model) return model;
      } catch (e) {
        throw new Error(error + " " + (e instanceof Error ? e.message : String(e)));
      }
    }
    throw new Error(error);
  }
}
