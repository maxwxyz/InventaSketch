// Office.js adapter: draws engine draw-plan units as native PowerPoint shapes (or an SVG picture), names and tags
// them, and reads InventaSketch groups back from the selection. Pure translation, no domain logic.
//
// Metadata (decision, see docs/en/hosts/office-web.md):
//  - shape name "ISK:<type>:<unitId>" on the group (members "…#n"): survives copy/paste and file round-trips;
//  - shape tags ISK_ID, ISK_TYPE, ISK_MODEL (compact model, chunked), ISK_BOUNDS (pt, for native-edit detection);
//    tags are the OOXML p:custDataLst store that the COM add-in reads via Shape.Tags;
//  - presentation tag ISK_M_<unitId> mirrors the model (PowerPointApi 1.3), used when shape tags are missing.

import type { CheckThresholds, PlanOp, PlanUnit } from "../engine/types";
import type { HostCapabilities } from "./capabilities";
import { DocumentMirror, LIMITS_KEY, parseThresholds, tagBounds, type HostBounds } from "./document-mirror";
import { t } from "../i18n";
import { UnitModelReader } from "./model-reader";

export const TAG_ID = "ISK_ID";
export const TAG_TYPE = "ISK_TYPE";
export const TAG_MODEL = "ISK_MODEL";
export const TAG_BOUNDS = "ISK_BOUNDS";
const TAG_ROTATION = "ISK_ROTATION";
export const TAG_MIRROR = "ISK_M_";
/** Conservative chunk size for tag values (no documented limit; COM and Office.js share the store). */
export const TAG_CHUNK = 30000;
/** Office.js shapes must never be 0 wide/high (PowerPoint for Mac substitutes one inch). */
export const MIN_EXTENT = 0.1;

export interface BoxPt { left: number; top: number; width: number; height: number }

export interface UnitOnSlide {
  unitId: string;
  shapeId?: string;
  mirrorId?: string;
  type: string;
  payload?: string;
  checkThresholds?: CheckThresholds;
  /** Bounds stored when the unit was drawn. */
  stored?: BoxPt & { rotation?: number };
  /** Current bounds on the slide. */
  current: BoxPt & { rotation?: number };
}

/** An engine document can contain only one object with each id; separate PowerPoint copies may share all those ids. */
export function assertImportableUnits(units: readonly { unitId: string }[]): void {
  const seen = new Set<string>();
  for (const { unitId } of units) {
    if (seen.has(unitId)) throw new Error(t("office.sharedModelId", unitId));
    seen.add(unitId);
  }
}

/** Splits a long tag value into chunks: KEY, KEY_2 … KEY_n (+ KEY_N = n when chunked). */
export function chunkTag(key: string, value: string, size = TAG_CHUNK): [string, string][] {
  if (value.length <= size) return [[key, value]];
  const parts: [string, string][] = [];
  for (let i = 0, n = 1; i < value.length; i += size, n++) parts.push([n === 1 ? key : `${key}_${n}`, value.slice(i, i + size)]);
  parts.push([`${key}_N`, String(parts.length)]);
  return parts;
}

/** Key of a unit's model mirror in the presentation tags as read back (tag keys come back in upper case). */
export function mirrorKey(unitId: string): string {
  return (TAG_MIRROR + unitId).toUpperCase();
}

export function joinTag(key: string, tags: Map<string, string>): string | undefined {
  const first = tags.get(key);
  if (first === undefined) return undefined;
  const n = Number(tags.get(`${key}_N`) ?? "1");
  if (!Number.isSafeInteger(n) || n < 1 || n > tags.size) return undefined;
  let s = first;
  for (let i = 2; i <= n; i++) {
    const part = tags.get(`${key}_${i}`);
    if (part === undefined) return undefined;
    s += part;
  }
  return s;
}

/** A stale tag copied from another drawing cannot identify the shape named by the host. */
export function ownedTags(tags: Map<string, string>, id: string, type: string): Map<string, string> {
  if ((tags.has(TAG_ID) && tags.get(TAG_ID) !== id) || (tags.has(TAG_TYPE) && tags.get(TAG_TYPE) !== type)) return new Map();
  return tags;
}

/** Unit id from a shape name "ISK:<type>:<id>" or "ISK:<type>:<id>#n". */
export function parseName(name: string | undefined): { type: string; unitId: string; mirrorId?: string } | undefined {
  const m = /^ISK:([^:]+):([^#@]+)(?:@(m[0-9a-f]{32}))?(?:#\d+)?$/.exec(name ?? "");
  return m ? { type: m[1], unitId: m[2], ...(m[3] ? { mirrorId: m[3] } : {}) } : undefined;
}

/** Office box for a line from (x1,y1) to (x2,y2): addLine draws top-left→bottom-right, LineInverse the other diagonal. */
export function lineBox(op: PlanOp): { box: BoxPt; inverse: boolean } {
  const x1 = op.x1 ?? 0, y1 = op.y1 ?? 0, x2 = op.x2 ?? 0, y2 = op.y2 ?? 0;
  const inverse = (x2 - x1) * (y2 - y1) < 0;
  return { box: safeBox({ left: Math.min(x1, x2), top: Math.min(y1, y2), width: Math.abs(x2 - x1), height: Math.abs(y2 - y1) }), inverse };
}

/** Never 0 wide/high: grows around the centre so horizontal/vertical lines stay in place. */
export function safeBox(b: BoxPt): BoxPt {
  const width = Number.isFinite(b.width) && b.width >= MIN_EXTENT ? b.width : MIN_EXTENT;
  const height = Number.isFinite(b.height) && b.height >= MIN_EXTENT ? b.height : MIN_EXTENT;
  return { left: b.left - (width - b.width) / 2, top: b.top - (height - b.height) / 2, width, height };
}

/** Adjustment of a rounded rectangle: corner radius over the short side (at most 0.5); undefined without a radius. */
export function cornerAdjustment(op: PlanOp): number | undefined {
  const short = Math.min(op.w ?? 0, op.h ?? 0);
  if (!op.radius || op.radius <= 0 || short <= 0) return undefined;
  return Math.min(0.5, op.radius / short);
}

const dashMap: Record<string, string> = {
  solid: "Solid", dash: "Dash", dashDot: "DashDot", dashDotDot: "DashDotDot", dot: "RoundDot", longDash: "LongDash",
};

function hex(color: string | undefined): string {
  return color && /^#[0-9a-f]{6}$/i.test(color) ? color.toUpperCase() : "#000000";
}

function applyStyle(s: PowerPoint.Shape, op: PlanOp): void {
  if (op.op !== "line") {
    if (op.fill && op.fill.kind === "solid") s.fill.setSolidColor(hex(op.fill.color));
    else s.fill.clear();
    if (op.opacity !== undefined && op.opacity < 1 && op.fill?.kind === "solid") s.fill.transparency = 1 - op.opacity;
  }
  if (!op.stroke) {
    s.lineFormat.visible = false;
    return;
  }
  s.lineFormat.visible = true;
  s.lineFormat.color = hex(op.stroke.color);
  s.lineFormat.weight = Math.max(0.25, op.stroke.weight);
  s.lineFormat.dashStyle = (dashMap[op.stroke.dash] ?? "Solid") as PowerPoint.ShapeLineDashStyle;
  if (op.opacity !== undefined && op.opacity < 1) s.lineFormat.transparency = 1 - op.opacity;
}

/** Creates the shapes of one native op (groups are flattened; the caller groups the whole unit). */
export function drawOp(shapes: PowerPoint.ShapeCollection, op: PlanOp, caps: HostCapabilities, out: PowerPoint.Shape[]): void {
  const box = () => safeBox({ left: op.x ?? 0, top: op.y ?? 0, width: op.w ?? 0, height: op.h ?? 0 });
  let s: PowerPoint.Shape;
  switch (op.op) {
    case "group":
      for (const c of op.children ?? []) drawOp(shapes, c, caps, out);
      return;
    case "rect": {
      s = shapes.addGeometricShape((op.radius ? "RoundRectangle" : "Rectangle") as PowerPoint.GeometricShapeType, box());
      // The corner radius as PowerPoint's adjustment (PowerPointApi 1.10, the set of shape.rotation); without it
      // PowerPoint's default of a sixth of the short side would be drawn.
      const adj = cornerAdjustment(op);
      if (adj !== undefined && caps.rotation) s.adjustments.set(0, adj);
      break;
    }
    case "ellipse":
      s = shapes.addGeometricShape("Ellipse" as PowerPoint.GeometricShapeType, box());
      break;
    case "shape":
      s = shapes.addGeometricShape((op.shape === "diamond" ? "Diamond" : "Triangle") as PowerPoint.GeometricShapeType, box());
      break;
    case "line": {
      const { box: lb, inverse } = lineBox(op);
      s = inverse ? shapes.addGeometricShape("LineInverse" as PowerPoint.GeometricShapeType, lb) : shapes.addLine("Straight" as PowerPoint.ConnectorType, lb);
      break;
    }
    case "text": {
      s = shapes.addTextBox(op.text ?? "", box());
      const tf = s.textFrame;
      tf.wordWrap = false;
      tf.autoSizeSetting = "AutoSizeNone" as PowerPoint.ShapeAutoSize;
      tf.leftMargin = tf.rightMargin = tf.topMargin = tf.bottomMargin = 0;
      tf.verticalAlignment = "Middle" as PowerPoint.TextVerticalAlignment;
      const font = tf.textRange.font;
      font.size = Math.max(1, op.fontSize ?? 10);
      font.color = hex(op.color);
      if (op.font) font.name = op.font.split(",")[0].trim();
      font.bold = !!op.bold;
      font.italic = !!op.italic;
      // ShapeFont.underline is part of PowerPointApi 1.4 (the same set as addTextBox), so no line fallback is needed.
      font.underline = (op.underline ? "Single" : "None") as PowerPoint.ShapeFontUnderlineStyle;
      tf.textRange.paragraphFormat.horizontalAlignment = (op.align === "left" ? "Left" : op.align === "right" ? "Right" : "Center") as PowerPoint.ParagraphHorizontalAlignment;
      s.fill.clear();
      s.lineFormat.visible = false;
      if (op.rotation && caps.rotation) s.rotation = op.rotation;
      out.push(s);
      return;
    }
    default:
      // polyline/freeform/svg never reach native drawing with Office.js capabilities (the engine lowers them).
      throw new Error(`Op '${op.op}' is not drawable with Office.js shapes.`);
  }
  applyStyle(s, op);
  if (op.rotation && caps.rotation) s.rotation = op.rotation;
  out.push(s);
}

/** The given slide, else the selected one (the first slide without the selection API). */
function targetSlide(context: PowerPoint.RequestContext, caps: HostCapabilities, slideId?: string): PowerPoint.Slide {
  if (slideId) return context.presentation.slides.getItem(slideId);
  return caps.selection ? context.presentation.getSelectedSlides().getItemAt(0) : context.presentation.slides.getItemAt(0);
}

const copyId = () => "m" + crypto.randomUUID().replace(/-/g, "");
const unitName = (type: string, id: string, key: string) => "ISK:" + type + ":" + id + (id === key ? "" : "@" + key);

/** Clicking a primitive in a native group identifies its enclosing drawing and its own reference bounds. */
async function selectedOwners(context: PowerPoint.RequestContext, caps: HostCapabilities): Promise<PowerPoint.Shape[]> {
  if (!caps.selection) return [];
  const fields = ["name", "id", "left", "top", "width", "height"];
  if (caps.rotation) fields.push("rotation");
  if (caps.groups) fields.push("level");
  const sel = context.presentation.getSelectedShapes();
  sel.load(fields.map(f => "items/" + f).join(","));
  await context.sync();
  const rows = sel.items.map(shape => ({ candidate: shape, owner: shape }));
  while (caps.groups) {
    const children = rows.filter(({ candidate }) => candidate.level > 0 && (!parseName(candidate.name) || /#\d+$/.test(candidate.name)));
    if (!children.length) break;
    for (const row of children) {
      row.candidate = row.candidate.parentGroup;
      row.candidate.load(fields.join(","));
    }
    await context.sync();
    for (const row of children)
      if (parseName(row.candidate.name) && !/#\d+$/.test(row.candidate.name)) row.owner = row.candidate;
  }
  return rows.map(row => row.owner);
}

/** Independent copies keep their engine object IDs; the shape name carries a persistent key for their document mirror. */
async function replaceUnits(context: PowerPoint.RequestContext, slide: PowerPoint.Slide, ids: Set<string>, caps: HostCapabilities, mirror?: DocumentMirror) {
  const slides = context.presentation.slides;
  slide.load("id");
  slides.load("items/id");
  await context.sync();
  for (const s of slides.items) s.shapes.load("items/name,items/id");
  await context.sync();
  const drawings = slides.items.flatMap(s => s.shapes.items.flatMap(shape => {
    const p = parseName(shape.name);
    return p && ids.has(p.unitId) ? [{ shape, slideId: s.id, type: p.type, id: p.unitId, key: p.mirrorId ?? p.unitId, member: /#\d+$/.exec(shape.name)?.[0] }] : [];
  }));
  const roots = drawings.filter(d => !d.member);
  const target = roots.filter(d => d.slideId === slide.id);
  const selectedKeys = new Map<string, string>();
  let selection: Set<string> | undefined;
  const reselect = new Set<string>();
  const removals: typeof drawings = [];
  for (const id of ids) {
    const matching = target.filter(d => d.id === id);
    let root = matching[0];
    if (matching.length > 1) {
      const selected = await selectedOwners(context, caps);
      const selectedSlides = caps.selection ? context.presentation.getSelectedSlides() : undefined;
      selectedSlides?.load("items/id");
      await context.sync();
      const sameSlide = selectedSlides?.items[0]?.id === slide.id;
      const exact = matching.filter(r => sameSlide && selected.some(s => s.id === r.shape.id));
      const picked = exact.length ? exact : matching.filter(r => sameSlide && selected.some(s =>
        parseName(s.name)?.mirrorId === r.key && parseName(s.name)?.unitId === id));
      const loose = drawings.some(d => d.slideId === slide.id && d.id === id && d.member &&
        matching.filter(r => r.key === d.key).length > 1);
      if (picked.length !== 1 || loose) {
        const german = Office.context.displayLanguage?.toLowerCase().startsWith("de");
        throw new Error(german ? "Zwei Zeichnungen teilen eine Modell-ID. Wählen Sie die einzelne Zeichnung auf der Folie aus."
          : "Two drawings share a model ID. Select the individual drawing on the slide.");
      }
      root = picked[0];
      selection ??= new Set(selected.map(s => s.id));
      reselect.add(id);
    }
    if (root) removals.push(root);
  }

  const models = new UnitModelReader(caps.modelCodec);
  const duplicates = roots.filter(root => roots.some(other => other !== root && other.key === root.key));
  const presentationTags = duplicates.length && caps.tags ? await readTags(context, context.presentation.tags) : new Map<string, string>();
  const copies = [];
  // Read and validate every independent model before changing any name, shape or document property.
  for (const root of duplicates) {
    const local = caps.tags ? ownedTags(await readTags(context, root.shape.tags), root.id, root.type) : new Map<string, string>();
    const payload = await models.read(root.id, root.type, root.key, joinTag(TAG_MODEL, local),
      mirror?.modelParts(root.key), joinTag(mirrorKey(root.key), presentationTags));
    let stored = referenceBounds(local, mirror?.bounds(root.key));
    if (payload && !stored) {
      root.shape.load(caps.rotation ? "left,top,width,height,rotation" : "left,top,width,height");
      await context.sync();
      const sh = root.shape;
      stored = { left: sh.left, top: sh.top, width: sh.width, height: sh.height, rotation: caps.rotation ? sh.rotation : undefined };
    }
    copies.push({ root, oldKey: root.key, payload, stored });
  }
  const shared = new Set<string>();
  for (const { root, oldKey, payload, stored } of copies) {
    if (shared.has(oldKey)) {
      root.key = copyId();
      root.shape.name = unitName(root.type, root.id, root.key);
      for (const m of drawings.filter(d => d.member && d.slideId === root.slideId && d.key === oldKey)) {
        if (copies.some(c => c.root !== root && c.oldKey === oldKey && c.root.slideId === root.slideId)) continue;
        m.key = root.key;
        m.shape.name = root.shape.name + m.member;
      }
    }
    shared.add(oldKey);
    if (payload && stored) mirror?.write(root.key, payload, stored);
    if (payload && caps.tags) mirrorTag(context.presentation.tags, root.key, payload);
  }
  const removed: string[] = [];
  for (const id of ids) {
    const root = removals.find(d => d.id === id);
    const parts = drawings.filter(d => d.member && d.slideId === slide.id && d.id === id);
    // Without native grouping PowerPoint can delete just the first primitive, leaving the other pieces on the slide.
    const orphanKey = !root && parts.length && parts.every(p => p.key === parts[0].key) ? parts[0].key : undefined;
    const previous = root?.key ?? orphanKey;
    selectedKeys.set(id, root?.key ?? (roots.some(d => d.key === (orphanKey ?? id)) ? copyId() : orphanKey ?? id));
    const old = parts.filter(p => p.key === previous);
    if (root) old.push(root);
    for (const d of old) {
      if (selection?.delete(d.shape.id)) reselect.add(id);
      removed.push(d.key);
      d.shape.delete();
    }
  }
  if (roots.length || removed.length) await context.sync();
  return { keys: selectedKeys, removed, selection, reselect };
}

function tagAll(shape: PowerPoint.Shape, unit: PlanUnit): void {
  shape.tags.add(TAG_ID, unit.id);
  shape.tags.add(TAG_TYPE, unit.type);
  for (const [k, v] of chunkTag(TAG_MODEL, unit.payload)) shape.tags.add(k, v);
}

function mirrorTag(tags: PowerPoint.TagCollection, id: string, payload: string): void {
  const key = TAG_MIRROR + id;
  const chunks = chunkTag(key, payload);
  for (const [k, v] of chunks) tags.add(k, v);
  // A presentation tag survives shape replacement. Ignore old chunks if the new model fits in one.
  if (chunks.length === 1) tags.add(key + "_N", "1");
}

async function storeBounds(context: PowerPoint.RequestContext, shape: PowerPoint.Shape, caps: HostCapabilities, unit: PlanUnit, key: string, mirror?: DocumentMirror): Promise<void> {
  shape.load(caps.rotation ? "left,top,width,height,rotation" : "left,top,width,height");
  await context.sync();
  const b: BoxPt & { rotation?: number } = { left: shape.left, top: shape.top, width: shape.width, height: shape.height };
  if (caps.rotation) b.rotation = shape.rotation;
  if (caps.tags) {
    shape.tags.add(TAG_BOUNDS, [b.left, b.top, b.width, b.height].join(";"));
    if (caps.rotation) shape.tags.add(TAG_ROTATION, String(b.rotation));
  }
  mirror?.write(key, unit.payload, b);
}

/** Draws native units on the current slide or `slideId` (replacing earlier shapes of the same units). */
export async function writeNativeUnits(units: PlanUnit[], caps: HostCapabilities, slideId?: string): Promise<void> {
  await PowerPoint.run(async (context) => {
    const slide = targetSlide(context, caps, slideId);
    const mirror = await DocumentMirror.load(context, caps.customProperties);
    const owners = await replaceUnits(context, slide, new Set(units.map((u) => u.id)), caps, mirror);
    for (const unit of units) {
      const key = owners.keys.get(unit.id)!;
      const name = unitName(unit.type, unit.id, key);
      const created: PowerPoint.Shape[] = [];
      for (const op of unit.ops) drawOp(slide.shapes, op, caps, created);
      if (created.length === 0) continue;
      let main: PowerPoint.Shape;
      if (caps.groups && created.length > 1) {
        created.forEach((s, i) => (s.name = `${name}#${i + 1}`));
        main = slide.shapes.addGroup(created);
      } else {
        created.forEach((s, i) => (s.name = i === 0 ? name : `${name}#${i + 1}`));
        main = created[0];
        // Without groups every part carries the id so the unit can still be found and replaced.
        if (caps.tags) created.slice(1).forEach((s) => s.tags.add(TAG_ID, unit.id));
      }
      main.name = name;
      if (caps.tags) {
        tagAll(main, unit);
        mirrorTag(context.presentation.tags, key, unit.payload);
      }
      if (owners.reselect.has(unit.id)) main.load("id");
      await context.sync();
      if (owners.reselect.has(unit.id)) owners.selection?.add(main.id);
      await storeBounds(context, main, caps, unit, key, mirror);
    }
    if (owners.selection) slide.setSelectedShapes([...owners.selection]);
    await context.sync();
  });
}

/** Inserts an SVG unit as a picture (ImageCoercion 1.2), then names and tags the inserted shape. */
export async function writeSvgUnit(unit: PlanUnit, caps: HostCapabilities): Promise<void> {
  const op = unit.ops.find((o) => o.op === "svg");
  if (!op?.svg) return;
  let key = unit.id;
  if (caps.shapes || caps.selection) {
    await PowerPoint.run(async (context) => {
      const slide = targetSlide(context, caps);
      const mirror = await DocumentMirror.load(context, caps.customProperties);
      const owners = await replaceUnits(context, slide, new Set([unit.id]), caps, mirror);
      key = owners.keys.get(unit.id)!;
      // Inserting while a shape is selected could replace or nest into it: clear the shape selection first.
      if (caps.selection) slide.setSelectedShapes([]);
      await context.sync();
    });
  }
  await new Promise<void>((resolve, reject) => {
    Office.context.document.setSelectedDataAsync(
      op.svg!,
      { coercionType: Office.CoercionType.XmlSvg, imageLeft: op.x, imageTop: op.y, imageWidth: op.w, imageHeight: op.h },
      (r: Office.AsyncResult<void>) => (r.status === Office.AsyncResultStatus.Succeeded ? resolve() : reject(new Error(r.error?.message ?? "SVG insert failed"))),
    );
  });
  if (!caps.selection) return; // cannot find the picture again without the selection API
  await PowerPoint.run(async (context) => {
    const sel = context.presentation.getSelectedShapes();
    sel.load("items/name");
    await context.sync();
    const pic = sel.items[0];
    if (!pic) return;
    const mirror = await DocumentMirror.load(context, caps.customProperties);
    pic.name = unitName(unit.type, unit.id, key);
    if (caps.tags) {
      tagAll(pic, unit);
      mirrorTag(context.presentation.tags, key, unit.payload);
    }
    await context.sync();
    if (caps.tags || mirror) await storeBounds(context, pic, caps, unit, key, mirror);
  });
}

/**
 * Writes units (native or SVG) in order onto the current slide or `slideId`. Native units go straight to that slide; a
 * picture can only be inserted into the shown slide (setSelectedDataAsync), so for SVG units on another slide that slide
 * is shown first and the previously shown one afterwards (PowerPointApi 1.5).
 */
export async function writeUnits(units: PlanUnit[], caps: HostCapabilities, slideId?: string): Promise<void> {
  const native = units.filter((u) => u.mode === "native");
  if (native.length) await writeNativeUnits(native, caps, slideId);
  const svg = units.filter((x) => x.mode === "svg");
  if (!svg.length) return;
  const shown = slideId && caps.selection ? await selectedSlideId() : undefined;
  const navigate = !!slideId && !!shown && shown !== slideId;
  if (navigate) await showSlide(slideId!);
  try {
    for (const u of svg) await writeSvgUnit(u, caps);
  } finally {
    if (navigate) await showSlide(shown!);
  }
}

async function selectedSlideId(): Promise<string | undefined> {
  return PowerPoint.run(async (context) => {
    const sel = context.presentation.getSelectedSlides();
    sel.load("items/id");
    await context.sync();
    return sel.items[0]?.id;
  });
}

async function showSlide(slideId: string): Promise<void> {
  await PowerPoint.run(async (context) => {
    context.presentation.setSelectedSlides([slideId]);
    await context.sync();
  });
}

/** Removes units from the current slide or `slideId`. */
export async function deleteUnitShapes(unitIds: string[], caps: HostCapabilities, slideId?: string): Promise<number> {
  if (!unitIds.length || !caps.shapes) return 0;
  return PowerPoint.run(async (context) => {
    const mirror = await DocumentMirror.load(context, caps.customProperties);
    const { removed } = await replaceUnits(context, targetSlide(context, caps, slideId), new Set(unitIds), caps, mirror);
    if (!removed.length || !caps.customProperties) return removed.length;
    const gone = new Map(removed.map(id => [id.toUpperCase(), id]));
    const slides = context.presentation.slides;
    slides.load("items/id");
    await context.sync();
    for (const slide of slides.items) slide.shapes.load("items/name");
    await context.sync();
    for (const slide of slides.items) for (const shape of slide.shapes.items) {
      const owner = parseName(shape.name);
      if (owner) gone.delete((owner.mirrorId ?? owner.unitId).toUpperCase());
    }
    if (gone.size) {
      for (const id of gone.values()) mirror?.remove(id);
      await context.sync();
    }
    return removed.length;
  });
}

async function readTags(context: PowerPoint.RequestContext, coll: PowerPoint.TagCollection): Promise<Map<string, string>> {
  coll.load("items/key,items/value");
  await context.sync();
  return new Map(coll.items.map((t) => [t.key.toUpperCase(), t.value]));
}

export async function readPresentationThresholds(caps: HostCapabilities): Promise<CheckThresholds | undefined> {
  if (!caps.customProperties && !caps.tags) return undefined;
  return PowerPoint.run(async context => {
    const mirror = await DocumentMirror.load(context, caps.customProperties);
    return mirror?.thresholds() ?? (caps.tags ? parseThresholds((await readTags(context, context.presentation.tags)).get(LIMITS_KEY)) : undefined);
  });
}

export async function writePresentationThresholds(caps: HostCapabilities, limits: CheckThresholds): Promise<void> {
  if (!caps.customProperties && !caps.tags) return;
  const json = JSON.stringify(limits);
  await PowerPoint.run(async context => {
    const mirror = await DocumentMirror.load(context, caps.customProperties);
    mirror?.writeThresholds(json);
    if (caps.tags) context.presentation.tags.add(LIMITS_KEY, json);
    await context.sync();
  });
}

/** Reads the selected InventaSketch unit (group, picture or member shape) with model and bounds. */
export async function readSelectedUnit(caps: HostCapabilities): Promise<UnitOnSlide | undefined> {
  return (await readSelectedUnits(caps))[0];
}

/**
 * Reads every selected InventaSketch unit (groups, pictures or member shapes; each unit once, in selection order) with
 * model and bounds.
 */
export async function readSelectedUnits(caps: HostCapabilities): Promise<UnitOnSlide[]> {
  if (!caps.selection) return [];
  return PowerPoint.run(async (context) => {
    const selected = await selectedOwners(context, caps);
    const mirror = await DocumentMirror.load(context, caps.customProperties);
    const presentationTags = caps.tags ? await readTags(context, context.presentation.tags) : new Map<string, string>();
    const checkThresholds = mirror?.thresholds() ?? parseThresholds(presentationTags.get(LIMITS_KEY));
    const out: UnitOnSlide[] = [];
    const models = new UnitModelReader(caps.modelCodec);
    // Selection order matters. A selected loose primitive represents its selected drawing, even if the root follows it.
    const byName = new Map(selected.map(s => [s.name, s]));
    const shapes = new Map<string, PowerPoint.Shape>(), members = new Set<string>();
    for (let shape of selected) {
      const base = shape.name?.replace(/#\d+$/, "");
      if (base && base !== shape.name && parseName(base)) {
        if (members.has(base)) continue;
        members.add(base);
        shape = byName.get(base) ?? shape;
      }
      shapes.set(shape.id, shape);
    }
    const tagLists = new Map<string, PowerPoint.TagCollection>();
    if (caps.tags && shapes.size) {
      for (const shape of shapes.values()) {
        const tags = shape.tags;
        tags.load("items/key,items/value");
        tagLists.set(shape.id, tags);
      }
      await context.sync();
    }
    const firstByKey = new Map<string, { index: number; member: boolean }>();
    for (const shape of shapes.values()) {
      const tags = new Map(tagLists.get(shape.id)?.items.map(t => [t.key.toUpperCase(), t.value]));
      const parsed = parseName(shape.name);
      const unitId = parsed?.unitId ?? tags.get(TAG_ID);
      if (!unitId) continue;
      const key = parsed?.mirrorId ?? unitId;
      const member = /#\d+$/.test(shape.name);
      const previous = firstByKey.get(key);
      if (previous && member) continue;
      const type = parsed?.type ?? tags.get(TAG_TYPE) ?? "";
      const local = ownedTags(tags, unitId, type);
      const payload = await models.read(unitId, type, key, joinTag(TAG_MODEL, local),
        mirror?.modelParts(key), joinTag(mirrorKey(key), presentationTags));
      // A loose member has different bounds from the unit recorded in the mirror.
      const stored = member ? undefined : storedBounds(local, mirror, key);
      const current: UnitOnSlide["current"] = { left: shape.left, top: shape.top, width: shape.width, height: shape.height };
      if (caps.rotation) current.rotation = shape.rotation;
      const index = previous?.member ? previous.index : out.length;
      if (!previous || previous.member) firstByKey.set(key, { index, member });
      out[index] = { unitId, shapeId: shape.id, mirrorId: parsed?.mirrorId, type, payload, stored, current, checkThresholds };
    }
    return out;
  });
}

export function storedBounds(tags: Map<string, string>, mirror: DocumentMirror | undefined, id: string): HostBounds | undefined {
  return referenceBounds(tags, mirror?.bounds(id));
}

function referenceBounds(tags: Map<string, string>, mirrored?: HostBounds): HostBounds | undefined {
  const tag = tags.get(TAG_BOUNDS), rotation = tags.get(TAG_ROTATION);
  const local = tagBounds(tag, rotation);
  // The old COM shape tag has four coordinates. Its matching document property also records the reference rotation.
  if (local && mirrored && tag?.includes(";") && rotation === undefined &&
      (["left", "top", "width", "height"] as const).every(k => Math.abs(local[k] - mirrored[k]) < 0.01))
    return { ...local, rotation: mirrored.rotation };
  return local ?? mirrored;
}

/** Clockwise rotation since drawing. Hosts without the rotation API cannot report a delta. */
export function nativeRotation(stored: HostBounds, current: HostBounds): number {
  if (stored.rotation === undefined || current.rotation === undefined) return 0;
  return ((current.rotation - stored.rotation + 180) % 360 + 360) % 360 - 180;
}

/** True if the user moved/resized/rotated the unit natively since it was drawn (tolerance 0.5 pt / 0.5°). */
export function nativelyEdited(u: UnitOnSlide): boolean {
  const s = u.stored;
  if (!s) return false;
  const d = (a: number, b: number) => Math.abs(a - b) > 0.5;
  return d(s.left, u.current.left) || d(s.top, u.current.top) || d(s.width, u.current.width) || d(s.height, u.current.height)
    || Math.abs(nativeRotation(s, u.current)) > 0.5;
}
