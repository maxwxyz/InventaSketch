// The custom-document-property format shared with LibreOffice and PowerPoint COM (ADR-0006).
// Office.js limits a string property to 255 characters. All three readers join base, base_1, base_2, ...
// until the first missing property, so they also read the larger chunks written by the desktop hosts.
import type { BoxPt } from "./powerpoint";
import type { CheckThresholds } from "../engine/types";

export type HostBounds = BoxPt & { rotation?: number };
export const LIMITS_KEY = "ISK_CHECK_LIMITS";
const chunkSize = 255;
const validId = /^[0-9A-Za-z_.-]{1,64}$/;

/** Old presentations have no property. An empty JSON object is an explicit reset and must override older units. */
export function parseThresholds(text?: string): CheckThresholds | undefined {
  if (!text) return undefined;
  try {
    const map = JSON.parse(text);
    const record = (v: unknown) => typeof v === "object" && v !== null && !Array.isArray(v);
    if (record(map) && Object.values(map).every(r => record(r) && Object.values(r as object).every(n => n === null || Number.isFinite(n)))) return map;
  } catch { /* Incomplete properties may still have an intact presentation tag or unit model. */ }
  return undefined;
}

function validBox(b: BoxPt): boolean {
  return [b.left, b.top, b.width, b.height].every(Number.isFinite) && b.width >= 0 && b.height >= 0;
}

/** Older web tags used JSON; the COM shape tag uses four numbers separated by semicolons. */
export function tagBounds(text?: string, rotation?: string): HostBounds | undefined {
  if (!text) return undefined;
  if (text.includes(";")) {
    const numbers = text.split(";");
    if (numbers.length !== 4 || numbers.some(n => !n.trim())) return undefined;
    const [left, top, width, height] = numbers.map(Number);
    const b = { left, top, width, height, rotation: rotation === undefined ? 0 : Number(rotation) };
    return validBox(b) && Number.isFinite(b.rotation) ? b : undefined;
  }
  try {
    const b = JSON.parse(text) as HostBounds;
    if (b && validBox(b) && (b.rotation === undefined || Number.isFinite(b.rotation))) return b;
  } catch { /* A damaged tag can still use the document mirror. */ }
  return undefined;
}

function propertyBounds(text?: string): HostBounds | undefined {
  if (!text) return undefined;
  try {
    const p = JSON.parse(text);
    const b = { left: p.x, top: p.y, width: p.w, height: p.h, rotation: ((360 - (p.r ?? 0) / 100) % 360 + 360) % 360 };
    if (validBox(b) && Number.isFinite(p.r ?? 0)) return b;
  } catch { /* Foreign or damaged property. */ }
  return undefined;
}

function boundsJson(b: HostBounds): string {
  const pt = (n: number) => Math.round(n * 1000) / 1000;
  const r = ((Math.round(-(b.rotation ?? 0) * 100) % 36000) + 36000) % 36000;
  return JSON.stringify({ x: pt(b.left), y: pt(b.top), w: pt(b.width), h: pt(b.height), r });
}

export class DocumentMirror {
  private readonly entries = new Map<string, { property: PowerPoint.CustomProperty; value: unknown }>();

  constructor(private readonly properties: PowerPoint.CustomPropertyCollection) {
    for (const p of properties.items) this.entries.set(p.key.toUpperCase(), { property: p, value: p.value });
  }

  static async load(context: PowerPoint.RequestContext, supported?: boolean): Promise<DocumentMirror | undefined> {
    if (!supported) return undefined;
    const properties = context.presentation.properties.customProperties;
    properties.load("items/key,items/value");
    await context.sync();
    return new DocumentMirror(properties);
  }

  private value(key: string): string | undefined {
    const v = this.entries.get(key.toUpperCase())?.value;
    return typeof v === "string" ? v : undefined;
  }

  private set(key: string, value: string): void {
    if (this.value(key) === value) return;
    this.entries.set(key.toUpperCase(), { property: this.properties.add(key, value), value });
  }

  private hasBounds(id: string): boolean {
    return this.entries.has(("ISK_BOUNDS_" + id).toUpperCase());
  }

  model(id: string): string | undefined {
    return this.modelParts(id)?.join("");
  }

  modelParts(id: string): string[] | undefined {
    if (!validId.test(id)) return undefined;
    const base = "ISK_MODEL_" + id;
    const first = this.value(base);
    if (first === undefined) return undefined;
    const parts = [first];
    for (let i = 1; ; i++) {
      // A separately named unit ending in "_1" owns its own property.
      if (this.hasBounds(id + "_" + i)) break;
      const part = this.value(base + "_" + i);
      if (part === undefined) break;
      parts.push(part);
    }
    return parts;
  }

  bounds(id: string): HostBounds | undefined {
    return validId.test(id) ? propertyBounds(this.value("ISK_BOUNDS_" + id)) : undefined;
  }

  thresholds(): CheckThresholds | undefined {
    let json = this.value(LIMITS_KEY);
    if (json === undefined) return undefined;
    for (let i = 1; ; i++) {
      const part = this.value(LIMITS_KEY + "_" + i);
      if (part === undefined) break;
      json += part;
    }
    return parseThresholds(json);
  }

  writeThresholds(json: string): void {
    const count = Math.ceil(json.length / chunkSize);
    for (let i = 0; i < count; i++)
      this.set(i ? LIMITS_KEY + "_" + i : LIMITS_KEY, json.slice(i * chunkSize, (i + 1) * chunkSize));
    const prefix = LIMITS_KEY + "_";
    for (const key of this.entries.keys()) {
      if (!key.startsWith(prefix)) continue;
      const suffix = key.slice(prefix.length);
      if (/^[1-9]\d*$/.test(suffix) && Number(suffix) >= count) this.delete(key);
    }
  }

  /** Upsert just this unit. Other units and unrelated custom document properties are left alone. */
  write(id: string, payload: string, bounds: HostBounds): void {
    if (!validId.test(id)) return;
    const base = "ISK_MODEL_" + id;
    const count = Math.max(1, Math.ceil(payload.length / chunkSize));
    // The legacy format has one namespace for chunks and units. Never overwrite another unit's base or chunk.
    const parent = /^(.*)_[1-9]\d*$/.exec(id);
    if (parent && this.value(base) !== undefined && this.value("ISK_MODEL_" + parent[1]) !== undefined && !this.hasBounds(id)) return;
    for (let i = 1; i < count; i++) if (this.hasBounds(id + "_" + i)) return;
    for (let i = 0; i < count; i++)
      this.set(i ? base + "_" + i : base, payload.slice(i * chunkSize, (i + 1) * chunkSize));
    this.set("ISK_BOUNDS_" + id, boundsJson(bounds));
    this.removeChunks(id, count);
  }

  /** Called only after the last drawing with this id has been removed from the presentation. */
  remove(id: string): void {
    if (!validId.test(id) || !this.hasBounds(id)) return;
    this.removeChunks(id, 1);
    this.delete("ISK_MODEL_" + id);
    this.delete("ISK_BOUNDS_" + id);
  }

  private delete(key: string): void {
    const k = key.toUpperCase();
    this.entries.get(k)?.property.delete();
    this.entries.delete(k);
  }

  private removeChunks(id: string, from: number): void {
    const prefix = ("ISK_MODEL_" + id + "_").toUpperCase();
    for (const key of this.entries.keys()) {
      if (!key.startsWith(prefix)) continue;
      const suffix = key.slice(prefix.length);
      if (/^[1-9]\d*$/.test(suffix) && Number(suffix) >= from && !this.hasBounds(id + "_" + suffix)) this.delete(key);
    }
  }
}
