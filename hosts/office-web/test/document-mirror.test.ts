import { afterEach, describe, expect, it, vi } from "vitest";
import { resolveExportSource, type ExportContext } from "../src/export";
import { lang, setLang } from "../src/i18n";
import { detectCapabilities, type HostCapabilities } from "../src/office/capabilities";
import { DocumentMirror } from "../src/office/document-mirror";
import { currentPresentation, type ModelCodec } from "../src/office/model-reader";
import { deleteUnitShapes, nativeRotation, nativelyEdited, parseName, readPresentationThresholds, readSelectedUnits, writeNativeUnits, writePresentationThresholds, writeSvgUnit } from "../src/office/powerpoint";
import { readSlideUnits } from "../src/office/slides";
import { SlideSync, type SyncHost } from "../src/office/sync";
import type { PlanUnit } from "../src/engine/types";

const caps: HostCapabilities = { office: true, tags: true, customProperties: true, shapes: true, rotation: true, selection: true, groups: true, svg: true };
const bounds = { left: 12, top: 24, width: 55, height: 30, rotation: 30 };

function mockCollection(initial: Record<string, string> = {}, max = Infinity) {
  const values = new Map(Object.entries(initial));
  return {
    values, load() {},
    get items() {
      return [...values].map(([key, value]) => ({ key, value, delete: () => values.delete(key) }));
    },
    add(key: string, value: string) {
      if (value.length > max) throw new Error("InvalidArgument");
      values.set(key, value);
      return { key, value, delete: () => values.delete(key) };
    },
  };
}

function drawing(payload: string, mode: "native" | "svg"): PlanUnit {
  return { id: "unit", type: "basic.rect", name: "ISK:basic.rect:unit", mode, payload, objectIds: ["unit"],
    bounds: { x: 12, y: 24, w: 55, h: 30 }, notes: [], ops: [mode === "svg" ? { op: "svg", svg: "<svg/>" }
      : { op: "rect", x: 12, y: 24, w: 55, h: 30, rotation: 30 }] };
}

function fakeOffice(initial: Record<string, string> = {}) {
  const properties = mockCollection(initial, 255);
  const tags = mockCollection();
  const shapes: ReturnType<typeof shape>[] = [];
  const otherShapes: ReturnType<typeof shape>[] = [];
  let nextId = 0;
  function shape(name: string, shapeTags: Record<string, string> = {}) {
    const id = String(++nextId);
    return { ...bounds, id, name, tags: mockCollection(shapeTags), load() {},
      fill: { clear() {} }, lineFormat: { visible: false }, delete(): void {
        const owner = shapes.some(s => s.id === id) ? shapes : otherShapes;
        owner.splice(owner.findIndex(s => s.id === id), 1);
      } };
  }
  function insert(name: string, shapeTags: Record<string, string> = {}) {
    const o = shape(name, shapeTags);
    shapes.push(o);
    return o;
  }
  let selected = shapes;
  const slide = { id: "s1", load() {}, setSelectedShapes() { selected = []; },
    shapes: { items: shapes, load() {}, addGeometricShape: () => insert("Rectangle") } };
  const other = { id: "s2", load() {}, shapes: { items: otherShapes, load() {}, addGeometricShape: () => {
    const rectangle = shape("Rectangle"); otherShapes.push(rectangle); return rectangle;
  } } };
  const presentation = { tags, properties: { customProperties: properties },
    getSelectedShapes: () => ({ items: selected, load() {} }), getSelectedSlides: () => ({ items: [slide], load() {}, getItemAt: () => slide }),
    slides: { items: [slide, other], load() {}, getItemAt: () => slide, getItem: (id: string) => id === slide.id ? slide : other } };
  const sync = vi.fn(async () => {});
  vi.stubGlobal("PowerPoint", { run: async (fn: (context: unknown) => unknown) => fn({ presentation, sync }) });
  vi.stubGlobal("Office", { CoercionType: { XmlSvg: "XmlSvg" }, AsyncResultStatus: { Succeeded: "ok" },
    context: { displayLanguage: "en", document: { setSelectedDataAsync(_data: string, _options: unknown, callback: (r: unknown) => void) {
      selected = [insert("Picture")];
      callback({ status: "ok" });
    } } } });
  return { properties, tags, shapes, insert, otherShapes, shape, sync, select: (s: ReturnType<typeof shape>[]) => { selected = s; } };
}

function setupFile(slices: (number[] | null)[], size = slices.reduce((sum, s) => sum + (s?.length ?? 0), 0)) {
  type Callback = (r: object) => void;
  const close = vi.fn((cb: Callback) => cb({ status: "ok" }));
  const open = vi.fn((_type: unknown, _opts: unknown, cb: Callback) => cb({ status: "ok", value: {
    size, sliceCount: slices.length, closeAsync: close, getSliceAsync(i: number, done: Callback) {
      const data = slices[i];
      done(data === null ? { status: "error", error: { message: "I/O" } }
        : { status: "ok", value: { index: i, size: data.length, data } });
    },
  } }));
  vi.stubGlobal("Office", { AsyncResultStatus: { Succeeded: "ok" }, FileType: { Compressed: "compressed" },
    PlatformType: { iOS: "iOS" }, context: { platform: "PC", document: { getFileAsync: open } } });
  return { open, close };
}

afterEach(() => vi.unstubAllGlobals());

describe("document-property interchange", () => {
  it("gates properties separately on PowerPointApi 1.7", () => {
    expect(detectCapabilities({ isSetSupported: (api, v) => api === "PowerPointApi" && v === "1.7" }).customProperties).toBe(true);
    expect(detectCapabilities({ isSetSupported: (_api, v) => v === "1.5" }).customProperties).toBe(false);
  });

  it.each(["native", "svg"] as const)("writes a %s model in 255-character properties and removes only its obsolete chunks", async mode => {
    const f = fakeOffice({ Other: "preserve", ISK_MODEL_unit_6: "stale", ISK_MODEL_other: "foreign model",
      ISK_BOUNDS_unit_9: "another unit", ISK_MODEL_unit_9: "another unit's model" });
    const payload = "isk1:" + "aB9/".repeat(165);
    const unit = drawing(payload, mode);
    if (mode === "svg") await writeSvgUnit(unit, caps); else await writeNativeUnits([unit], caps);
    expect(f.properties.values.get("ISK_MODEL_unit")).toHaveLength(255);
    expect(["ISK_MODEL_unit", "ISK_MODEL_unit_1", "ISK_MODEL_unit_2"].map(k => f.properties.values.get(k)).join("")).toBe(payload);
    expect(JSON.parse(f.properties.values.get("ISK_BOUNDS_unit")!)).toEqual({ x: 12, y: 24, w: 55, h: 30, r: 33000 });
    expect(f.properties.values.has("ISK_MODEL_unit_6")).toBe(false);
    expect(f.properties.values.get("ISK_MODEL_unit_9")).toBe("another unit's model");
    expect(f.properties.values.get("Other")).toBe("preserve");
    expect(f.properties.values.get("ISK_MODEL_other")).toBe("foreign model");
    expect(f.shapes[0].tags.values.get("ISK_BOUNDS")).toBe("12;24;55;30");
    expect(f.shapes[0].tags.values.get("ISK_MODEL")).toBe(payload);
  });

  it("recovers a named LibreOffice drawing without tags, including its native move and rotation", async () => {
    const first = "isk1:" + "X".repeat(59995);
    const f = fakeOffice({ ISK_MODEL_unit: first, ISK_MODEL_unit_1: "abCd==", ISK_BOUNDS_unit: '{"x":12,"y":24,"w":55,"h":30,"r":100}' });
    const main = f.insert("ISK:basic.rect:unit");
    main.left += 20;
    main.rotation = 1;
    f.tags.add("ISK_M_UNIT", "outdated");
    const [unit] = await readSelectedUnits(caps);
    expect(unit.payload).toBe(first + "abCd==");
    expect(unit.stored).toEqual({ ...bounds, rotation: 359 });
    expect(nativeRotation(unit.stored!, unit.current)).toBe(2);
    expect(nativelyEdited(unit)).toBe(true);
    const fromSlide = (await readSlideUnits(caps))[0].units;
    expect(fromSlide).toHaveLength(1);
    expect(fromSlide[0]).toMatchObject({ payload: unit.payload, stored: unit.stored, current: unit.current });
    f.insert("ISK:basic.rect:unit");
    expect((await readSlideUnits(caps))[0].units).toHaveLength(2);
    await expect(writeNativeUnits([drawing("replacement", "native")], caps)).rejects.toThrow(/share a model ID/);
    expect(f.shapes).toHaveLength(2);
    expect(f.properties.values.get("ISK_MODEL_unit")).toBe(first);
  });

  it("keeps COM shape tags primary and reads legacy web bounds without properties", async () => {
    const f = fakeOffice({ ISK_MODEL_unit: "older" });
    const shape = f.insert("ISK:basic.rect:unit", { ISK_ID: "unit", ISK_MODEL: "new", ISK_MODEL_2: "er", ISK_MODEL_N: "2",
      ISK_BOUNDS: "1;2;30;40" });
    expect((await readSelectedUnits(caps))[0]).toMatchObject({ payload: "newer", stored: { left: 1, top: 2, width: 30, height: 40, rotation: 0 } });
    shape.tags.values.clear();
    shape.tags.add("ISK_BOUNDS", JSON.stringify(bounds));
    f.tags.add("ISK_M_UNIT", "legacy");
    expect((await readSelectedUnits({ ...caps, customProperties: false }))[0]).toMatchObject({ payload: "legacy", stored: bounds });
  });

  it("reads each verified source in preference order without opening a file", async () => {
    const f = fakeOffice({ ISK_MODEL_unit: "valid mirror" });
    const shape = f.insert("ISK:basic.rect:unit", { ISK_MODEL: "damaged tag" });
    f.tags.add("ISK_M_UNIT", "valid presentation");
    const codec: ModelCodec = { IsDocumentModel: s => s.startsWith("valid "), RecoverDocumentModel: vi.fn() };
    const host = { ...caps, modelCodec: codec };
    expect((await readSlideUnits(host))[0].units[0].payload).toBe("valid mirror");
    shape.tags.add("ISK_MODEL", "valid shape");
    expect((await readSelectedUnits(host))[0].payload).toBe("valid shape");
    shape.tags.add("ISK_ID", "other");
    shape.tags.add("ISK_BOUNDS", "200;300;10;12");
    expect((await readSelectedUnits(host))[0]).toMatchObject({ unitId: "unit", payload: "valid mirror", stored: undefined });
    expect((await readSlideUnits(host))[0].units[0]).toMatchObject({ unitId: "unit", payload: "valid mirror" });
    shape.tags.values.delete("ISK_ID");
    shape.tags.add("ISK_MODEL", "damaged tag");
    f.properties.add("ISK_MODEL_unit", "damaged mirror");
    expect((await readSelectedUnits(host))[0].payload).toBe("valid presentation");
    expect(codec.RecoverDocumentModel).not.toHaveBeenCalled();
  });

  it("reads a drawing once when many of its primitives are on the slide or selected before its root", async () => {
    const f = fakeOffice();
    const root = Object.assign(f.insert("ISK:basic.rect:unit", { ISK_MODEL: "root" }), { level: 0 });
    const members = Array.from({ length: 200 }, (_, i) =>
      Object.assign(f.insert(root.name + "#" + (i + 1)), { level: 1, parentGroup: root }));
    for (let i = 0; i < 200; i++) f.insert("Rectangle " + i);
    const validate = vi.fn((payload: string) => payload === "root");
    const host = { ...caps, customProperties: false, modelCodec: { IsDocumentModel: validate, RecoverDocumentModel: vi.fn() } };
    expect((await readSlideUnits(host))[0].units).toHaveLength(1);
    expect(validate).toHaveBeenCalledTimes(1);
    f.select([...members, root]);
    for (const groups of [false, true]) {
      f.sync.mockClear();
      validate.mockClear();
      expect((await readSelectedUnits({ ...host, groups })).map(s => s.shapeId)).toEqual([root.id]);
      expect(validate).toHaveBeenCalledTimes(1);
      expect(f.sync.mock.calls.length).toBeLessThanOrEqual(4);
    }
  });

  it("reads and releases one snapshot for two clipped properties, checking both against their own live parts", async () => {
    const prefix = "isk1:" + "a".repeat(250), alias = "m" + "2".repeat(32);
    const f = fakeOffice({ ISK_MODEL_unit: prefix, ["ISK_MODEL_" + alias]: prefix, ISK_MODEL_unit_1: "other",
      ISK_BOUNDS_unit_1: "{}" });
    f.insert("ISK:basic.rect:unit");
    f.otherShapes.push(f.shape("ISK:basic.rect:unit@" + alias));
    const file = setupFile([[80, 75], [10, 20]]);
    const recover = vi.fn((_bytes: Uint8Array, key: string) => key === alias ? "model 4 A" : "model 2 A");
    const slides = await readSlideUnits({ ...caps, modelCodec: { IsDocumentModel: () => false, RecoverDocumentModel: recover } });
    expect(slides.map(s => s.units[0].payload)).toEqual(["model 2 A", "model 4 A"]);
    for (const [i, key] of ["unit", alias].entries())
      expect(recover).toHaveBeenNthCalledWith(i + 1, Uint8Array.of(80, 75, 10, 20), key, "unit", "basic.rect", JSON.stringify([prefix]));
    expect(file.open).toHaveBeenCalledTimes(1);
    expect(file.close).toHaveBeenCalledTimes(1);
  });

  it("reports unreadable metadata and prevents imports and live writes after a failed read", async () => {
    const prefix = "isk1:" + "a".repeat(250);
    const f = fakeOffice({ ISK_MODEL_unit: prefix });
    f.insert("ISK:basic.rect:unit", { ISK_MODEL: "damaged" });
    const host = { ...caps, modelCodec: { IsDocumentModel: () => false, RecoverDocumentModel: () => "" } };
    const importCompact = vi.fn(), drawPlan = vi.fn();
    const sync = new SlideSync({ host, session: () => ({ importCompact, drawPlan }) } as unknown as SyncHost);
    await expect(sync.loadSelection()).rejects.toThrow(/unit/);
    await expect(sync.insert()).rejects.toThrow(/unit/);
    expect(importCompact).not.toHaveBeenCalled();
    expect(drawPlan).not.toHaveBeenCalled();
    expect(f.properties.values.get("ISK_MODEL_unit")).toBe(prefix);
    expect(f.shapes).toHaveLength(1);
  });

  it("closes the Office file on a bad slice, missing bytes or excessive size", async () => {
    for (const params of [{ slices: [[1], null], size: 2 }, { slices: [[1]], size: 2 },
      { slices: [[1]], size: 64 * 1024 * 1024 + 1 }]) {
      const file = setupFile(params.slices, params.size);
      await expect(currentPresentation()).rejects.toThrow();
      expect(file.close).toHaveBeenCalledTimes(1);
    }
  });

  it("preserves a separate named unit in a colliding chunk namespace", () => {
    const props = mockCollection({ ISK_MODEL_u: "first", ISK_MODEL_u_1: "owned separately", ISK_BOUNDS_u_1: '{"x":0,"y":0,"w":1,"h":1}' });
    const mirror = new DocumentMirror(props as unknown as PowerPoint.CustomPropertyCollection);
    expect(mirror.model("u")).toBe("first");
    mirror.write("u", "x".repeat(300), bounds);
    expect(props.values.get("ISK_MODEL_u_1")).toBe("owned separately");
  });

  it("keeps duplicate slide payloads independent after redraw, tag removal and a second edit", async () => {
    const f = fakeOffice({ ISK_MODEL_unit: "3 A", ISK_BOUNDS_unit: '{"x":12,"y":24,"w":55,"h":30,"r":33000}' });
    f.insert("ISK:basic.rect:unit", { ISK_MODEL: "2 A", ISK_BOUNDS: "12;24;55;30" });
    f.otherShapes.push(f.shape("ISK:basic.rect:unit", { ISK_MODEL: "3 A", ISK_BOUNDS: "90;24;55;30" }));
    await writeNativeUnits([drawing("3 A", "native")], caps, "s2");
    const name = f.otherShapes[0].name;
    const parsed = parseName(name)!;
    expect(parsed.unitId).toBe("unit");
    expect(parsed.mirrorId).toMatch(/^m[0-9a-f]{32}$/);
    expect(f.properties.values.get("ISK_MODEL_unit")).toBe("2 A");
    expect(f.properties.values.get("ISK_MODEL_" + parsed.mirrorId)).toBe("3 A");
    f.tags.values.clear(); f.shapes[0].tags.values.clear(); f.otherShapes[0].tags.values.clear();
    expect((await readSlideUnits(caps)).map(s => s.units[0].payload)).toEqual(["2 A", "3 A"]);
    await writeNativeUnits([drawing("4 A", "native")], caps, "s2");
    expect(f.otherShapes[0].name).toBe(name);
    expect(f.shapes[0].name).toBe("ISK:basic.rect:unit");
    expect(f.properties.values.get("ISK_MODEL_unit")).toBe("2 A");
    expect(f.properties.values.get("ISK_MODEL_" + parsed.mirrorId)).toBe("4 A");
  });

  it("edits one selected same-slide copy without touching its neighbour", async () => {
    const f = fakeOffice();
    f.insert("ISK:basic.rect:unit", { ISK_MODEL: "2 A", ISK_BOUNDS: "12;24;55;30" });
    const selected = f.insert("ISK:basic.rect:unit", { ISK_MODEL: "3 A", ISK_BOUNDS: "100;24;55;30" });
    f.select([selected]);
    await writeSvgUnit(drawing("4 A", "svg"), caps);
    const loaded = await readSelectedUnits(caps);
    expect(loaded[0].payload).toBe("4 A");
    expect(f.shapes).toHaveLength(2);
    expect(f.shapes[0].tags.values.get("ISK_MODEL")).toBe("2 A");
    expect(parseName(f.shapes[1].name)?.mirrorId).toBeDefined();
  });

  it.each(["en", "de"] as const)("preserves both physical resistors and reports an unrepresentable export or import in %s", async language => {
    const before = lang();
    setLang(language);
    try {
      const first = "m" + "1".repeat(32), second = "m" + "2".repeat(32);
      const payload = async (current: string) => {
        const json = JSON.stringify({ format: "inventasketch-document", version: 1, pages: [{ id: "p", order: ["unit"] }],
          objects: { unit: { id: "unit", type: "elec.resistor", params: { current } } } });
        const bytes = await new Response(new Blob([json]).stream().pipeThrough(new CompressionStream("gzip"))).arrayBuffer();
        return "isk1:" + btoa(String.fromCharCode(...new Uint8Array(bytes)));
      };
      const two = await payload("2 A"), three = await payload("3 A");
      const f = fakeOffice({ ["ISK_MODEL_" + first]: two, ["ISK_MODEL_" + second]: three });
      const original = f.insert("ISK:elec.resistor:unit@" + first), copy = f.insert("ISK:elec.resistor:unit@" + second);
      const message = language === "de" ? /teilen die Modell-ID unit/ : /share the model ID unit/;
      const readSlide = async () => (await readSlideUnits(caps))[0];
      const units = (await readSlide()).units;
      expect(units.map(u => u.mirrorId)).toEqual([first, second]);
      expect(units.map(u => u.payload)).toEqual([two, three]);
      const imported = vi.fn(() => ({ selection: ["unit"] })), createSession = vi.fn(), adopt = vi.fn();
      const sync = new SlideSync({ session: () => ({ importCompact: imported }), host: caps, adopt } as unknown as SyncHost);
      await expect(sync.loadSelection()).rejects.toThrow(message);
      expect(adopt).not.toHaveBeenCalled();
      expect(imported).not.toHaveBeenCalled();
      const settings = { engine: { createSession }, editor: {}, slideAccess: true, lang: language,
        readSlide, checkSelection: () => sync.checkSelection() };
      for (const selection of [[], ["unit"]]) {
        const context = { ...settings, state: { selection, objects: [{ id: "unit" }], pageWidth: 254, pageHeight: 190 } } as unknown as ExportContext;
        await expect(resolveExportSource(context)).rejects.toThrow(message);
      }
      expect(createSession).not.toHaveBeenCalled();
      expect(f.shapes).toEqual([original, copy]);
      expect([...f.properties.values.values()]).toEqual(units.map(u => u.payload));
      f.select([copy]);
      await sync.loadSelection();
      expect(imported).toHaveBeenCalledWith(units[1].payload, undefined);
    } finally { setLang(before); }
  });

  it("resolves a selected native primitive to its aliased group and uses the group's bounds", async () => {
    const key = "m" + "a".repeat(32);
    const f = fakeOffice({ ISK_MODEL_unit: "original", ["ISK_MODEL_" + key]: "copy",
      ["ISK_BOUNDS_" + key]: '{"x":12,"y":24,"w":55,"h":30,"r":33000}' });
    const group = f.insert("ISK:basic.rect:unit@" + key);
    const child = Object.assign(f.shape("Freeform"), { level: 1, parentGroup: group, width: 2 });
    f.select([child]);
    const [read] = await readSelectedUnits(caps);
    expect(read).toMatchObject({ unitId: "unit", payload: "copy", stored: bounds, current: bounds });
  });

  it("persists presentation limits through redraw-independent edits and an explicit reset", async () => {
    const f = fakeOffice({ ISK_CHECK_LIMITS_OTHER: "preserve" });
    const limits = Object.fromEntries(Array.from({ length: 30 }, (_, n) => ["rule." + n, { max: n + 0.5 }]));
    const imported = vi.fn(() => ({ selection: ["unit"] }));
    const sync = new SlideSync({ host: caps, session: () => ({ importCompact: imported }), adopt() {} } as unknown as SyncHost);
    await sync.scheduleThresholds(limits);
    expect(f.properties.values.get("ISK_CHECK_LIMITS")).toHaveLength(255);
    expect(f.properties.values.has("ISK_CHECK_LIMITS_1")).toBe(true);
    expect(await readPresentationThresholds(caps)).toEqual(limits);
    expect(await readPresentationThresholds({ ...caps, customProperties: false })).toEqual(limits);
    f.insert("ISK:basic.rect:unit#2", { ISK_ID: "unit", ISK_MODEL: "model with old limits" });
    await sync.scheduleThresholds({});
    expect(f.properties.values.get("ISK_CHECK_LIMITS")).toBe("{}");
    expect(f.properties.values.has("ISK_CHECK_LIMITS_1")).toBe(false);
    expect(f.properties.values.get("ISK_CHECK_LIMITS_OTHER")).toBe("preserve");
    f.tags.add("ISK_CHECK_LIMITS", JSON.stringify(limits));
    await sync.loadSelection();
    expect(imported).toHaveBeenCalledWith("model with old limits", {});
    await writePresentationThresholds({ ...caps, customProperties: false }, { fallback: { min: 2 } });
    expect(await readPresentationThresholds({ ...caps, customProperties: false })).toEqual({ fallback: { min: 2 } });
  });

  it("removes only the document properties of an actually deleted drawing", async () => {
    const f = fakeOffice({ Notes: "user", ISK_MODEL_unit: "first", ISK_MODEL_unit_1: "and rest",
      ISK_BOUNDS_unit: "bounds", ISK_MODEL_other: "untouched", ISK_BOUNDS_other: "bounds" });
    f.insert("ISK:basic.rect:unit");
    expect(await deleteUnitShapes(["unit", "other"], caps)).toBe(1);
    expect(Object.fromEntries(f.properties.values)).toEqual({ Notes: "user", ISK_MODEL_other: "untouched", ISK_BOUNDS_other: "bounds" });
  });
});
