import { afterEach, describe, expect, it, vi } from "vitest";
import { Engine } from "../src/engine/client";
import { ThumbnailLoader } from "../src/ui/library";

type Callback = (entries: { target: Element; isIntersecting: boolean }[]) => void;

class FakeObserver {
  static last: FakeObserver;
  readonly observed = new Set<Element>();
  constructor(readonly callback: Callback, readonly options: { root: Element }) { FakeObserver.last = this; }
  observe(e: Element) { this.observed.add(e); }
  unobserve(e: Element) { this.observed.delete(e); }
  disconnect() { this.observed.clear(); }
}

const entry = () => ({}) as Element;
const draw = () => "<svg/>";
const image = () => ({ src: "" }) as HTMLImageElement;

describe("library thumbnails", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("loads an image once its entry comes into view and then stops watching it", () => {
    vi.stubGlobal("IntersectionObserver", FakeObserver);
    const root = entry(), near = entry(), far = entry(), a = image(), b = image();
    const loader = new ThumbnailLoader(root);
    loader.add(near, a, draw);
    loader.add(far, b, draw);
    expect([a.src, b.src]).toEqual(["", ""]);
    expect(FakeObserver.last.options.root).toBe(root);
    FakeObserver.last.callback([{ target: near, isIntersecting: true }, { target: far, isIntersecting: false }]);
    expect(a.src).toMatch(/^data:image\/svg\+xml/);
    expect(b.src).toBe("");
    expect([...FakeObserver.last.observed]).toEqual([far]);
  });

  it("forgets the entries of a list that is built again", () => {
    vi.stubGlobal("IntersectionObserver", FakeObserver);
    const old = entry(), img = image();
    const loader = new ThumbnailLoader(entry());
    loader.add(old, img, draw);
    loader.clear();
    expect(FakeObserver.last.observed.size).toBe(0);
    FakeObserver.last.callback([{ target: old, isIntersecting: true }]);
    expect(img.src).toBe("");
  });

  it("loads at once where the browser cannot watch the scroll position", () => {
    vi.stubGlobal("IntersectionObserver", undefined);
    const img = image();
    new ThumbnailLoader(entry()).add(entry(), img, draw);
    expect(img.src).toMatch(/^data:image\/svg\+xml/);
  });
});

describe("catalog", () => {
  it("asks the engine for a drawing when it is read, once per item", () => {
    const calls: string[] = [];
    const items = [{ id: "a", thumbnail: "" }, { id: "b", thumbnail: "" }];
    const engine = new Engine({ call(method, json) {
      const args = JSON.parse(json);
      calls.push(method === "catalog" ? `catalog ${args.thumbnails}` : `${method} ${args.itemId} ${args.lang}`);
      return JSON.stringify({ ok: true, result: method === "catalog" ? { items } : { svg: `<svg id="${args.itemId}"/>` } });
    } });
    const catalog = engine.catalog("de");
    expect(calls).toEqual(["catalog false"]);
    expect([catalog.items[1].thumbnail, catalog.items[1].thumbnail]).toEqual(['<svg id="b"/>', '<svg id="b"/>']);
    expect(calls).toEqual(["catalog false", "thumbnail b de"]);
  });
});
