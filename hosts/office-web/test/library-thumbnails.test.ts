import { afterEach, describe, expect, it, vi } from "vitest";
import { Engine } from "../src/engine/client";
import { GrowingList, ThumbnailLoader } from "../src/ui/library";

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

/** A scrolled one-column list without a DOM: every entry is 80 px high, 400 px are visible. */
class FakeList {
  children: FakeEntry[] = [];
  scrollTop = 0;
  get firstElementChild() { return this.children[0]; }
  append(...entries: FakeEntry[]) { for (const e of entries) { e.list = this; this.children.push(e); } }
  replaceChildren() { this.children = []; }
  getBoundingClientRect() { return { top: 0, bottom: 400 }; }
  get names() { return this.children.map((e) => e.name); }
}

class FakeEntry {
  list?: FakeList;
  readonly style = { height: "" };
  constructor(readonly name: string) {}
  remove() { if (this.list) this.list.children = this.list.children.filter((e) => e !== this); }
  getBoundingClientRect() { return { top: this.list!.children.indexOf(this) * 80 - this.list!.scrollTop }; }
}

describe("library list", () => {
  afterEach(() => vi.unstubAllGlobals());

  const setup = () => {
    const root = new FakeList(), rest = new FakeEntry("rest"), created: number[] = [];
    const list = new GrowingList(root as unknown as HTMLElement, rest as unknown as HTMLElement);
    const show = (count: number) => list.show(count, (i) => { created.push(i); return new FakeEntry(`${i}`) as unknown as HTMLElement; });
    const report = (isIntersecting: boolean) => FakeObserver.last.callback([{ target: rest as unknown as Element, isIntersecting }]);
    return { root, rest, created, show, report };
  };

  it("creates the first entries and keeps the length of the whole list", () => {
    vi.stubGlobal("IntersectionObserver", FakeObserver);
    const { root, rest, created, show, report } = setup();
    show(1000);
    report(false);
    expect(created.length).toBe(GrowingList.CHUNK);
    expect(root.names.at(-1)).toBe("rest");
    expect(rest.style.height).toBe(`${(1000 - GrowingList.CHUNK) * 80}px`);
  });

  it("creates everything up to the visible part when it is scrolled there, once and in order", () => {
    vi.stubGlobal("IntersectionObserver", FakeObserver);
    const { root, created, show, report } = setup();
    show(1000);
    report(true);
    expect(created.length).toBe(2 * GrowingList.CHUNK);
    root.scrollTop = 500 * 80;
    report(true);
    expect(created.length).toBe((root.scrollTop + 400 + GrowingList.MARGIN) / 80);
    root.scrollTop = 995 * 80;
    report(true);
    expect(created).toEqual(Array.from({ length: 1000 }, (_, i) => i));
    expect(root.names).toEqual(created.map(String));
  });

  it("starts again at the top with a new list", () => {
    vi.stubGlobal("IntersectionObserver", FakeObserver);
    const { root, created, show } = setup();
    show(1000);
    root.scrollTop = 900;
    created.length = 0;
    show(3);
    expect(created).toEqual([0, 1, 2]);
    expect(root.names).toEqual(["0", "1", "2"]);
    expect(root.scrollTop).toBe(0);
    expect(FakeObserver.last.observed.size).toBe(0);
  });

  it("creates the whole list where the browser cannot watch the scroll position", () => {
    vi.stubGlobal("IntersectionObserver", undefined);
    const { root, created, show } = setup();
    show(200);
    expect(created.length).toBe(200);
    expect(root.names).not.toContain("rest");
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
