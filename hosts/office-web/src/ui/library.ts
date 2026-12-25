// Searchable library with categories, favourites and SVG thumbnails. Click = insert at pointer (with snapping
// ghost, Esc cancels), double click/Enter = insert in the middle of the view, drag = drop onto the stage.

import type { Catalog, CatalogItem } from "../engine/types";
import { t } from "../i18n";
import { h, svgDataUrl } from "./dom";
import { icon } from "./icons";

export interface LibraryHost {
  favourites(): string[];
  toggleFavourite(id: string): void;
  startInsert(item: CatalogItem): void;
  insertNow(item: CatalogItem): void;
  dragStart(item: CatalogItem | undefined): void;
  pendingId(): string | undefined;
  /** Ranked item ids for a typed query (engine `search`: both languages, umlauts folded, recent first); optional. */
  rank?(query: string): string[];
}

/**
 * Items for a query in the engine's ranking (`rankedIds`), kept to the category ("*" all, "fav" favourites); falls back to
 * {@link filterItems} without a ranking.
 */
export function rankedItems(catalog: Catalog, rankedIds: string[], category: string, favourites: string[]): CatalogItem[] {
  const byId = new Map(catalog.items.map((i) => [i.id, i] as const));
  const fav = new Set(favourites);
  return rankedIds.map((id) => byId.get(id)).filter((i): i is CatalogItem => !!i).filter((i) => {
    if (category === "fav") return fav.has(i.id);
    return category === "*" || i.category === category;
  });
}

/** Filters items by free text (all terms must match name/keywords/category) and category ("*" all, "fav"). */
export function filterItems(catalog: Catalog, query: string, category: string, favourites: string[]): CatalogItem[] {
  const terms = query.toLowerCase().split(/\s+/).filter(Boolean);
  const fav = new Set(favourites);
  return catalog.items.filter((i) => {
    if (category === "fav" && !fav.has(i.id)) return false;
    if (category !== "*" && category !== "fav" && i.category !== category) return false;
    if (!terms.length) return true;
    const hay = [i.name, i.category, i.typeId, ...i.keywords].join(" ").toLowerCase();
    return terms.every((x) => hay.includes(x));
  });
}

/**
 * Draws and sets a thumbnail only when its entry comes near the visible part of the list. The engine draws each one, and
 * the browser loads every SVG image as a document of its own; doing that for the whole library at once blocks the page.
 */
export class ThumbnailLoader {
  private readonly waiting = new Map<Element, () => void>();
  private readonly observer?: IntersectionObserver;

  constructor(root: Element) {
    if (typeof IntersectionObserver === "undefined") return;
    this.observer = new IntersectionObserver((entries) => {
      for (const e of entries) if (e.isIntersecting) this.show(e.target);
    }, { root, rootMargin: "150px 0px" });
  }

  /** `entry` is observed because an image without a source has no size. */
  add(entry: Element, img: HTMLImageElement, svg: () => string): void {
    this.waiting.set(entry, () => { img.src = svgDataUrl(svg()); });
    if (this.observer) this.observer.observe(entry);
    else this.show(entry);
  }

  /** Forgets all entries (the list is built again). */
  clear(): void {
    this.observer?.disconnect();
    this.waiting.clear();
  }

  private show(entry: Element): void {
    this.waiting.get(entry)?.();
    this.waiting.delete(entry);
    this.observer?.unobserve(entry);
  }
}

/**
 * A long list whose entries are created only when the list is scrolled near them: building all of the library's entries
 * at once takes a noticeable part of the start. Entries stay once they are there (focus, drags). The placeholder behind
 * the last entry is as high as the missing ones, so the scroll bar shows the length of the whole list.
 */
export class GrowingList {
  /** Entries created at once; more than a tall library panel shows. */
  static readonly CHUNK = 60;
  /** Distance (px) to the visible part at which further entries are created. */
  static readonly MARGIN = 400;
  private readonly observer?: IntersectionObserver;
  private created = 0;
  private count = 0;
  private create!: (index: number) => HTMLElement;

  constructor(private readonly root: HTMLElement, private readonly rest: HTMLElement) {
    if (typeof IntersectionObserver === "undefined") return;
    this.observer = new IntersectionObserver((entries) => this.fill(entries[entries.length - 1].isIntersecting),
      { root, rootMargin: `${GrowingList.MARGIN}px 0px` });
  }

  /** Replaces the list; it starts at the top. */
  show(count: number, create: (index: number) => HTMLElement): void {
    this.observer?.unobserve(this.rest);
    this.root.replaceChildren();
    this.root.scrollTop = 0;
    this.rest.style.height = "0";
    this.count = count;
    this.create = create;
    this.created = 0;
    this.append(this.observer ? GrowingList.CHUNK : count);
  }

  private append(n: number): void {
    const end = Math.min(this.count, this.created + n);
    const entries: HTMLElement[] = [];
    while (this.created < end) entries.push(this.create(this.created++));
    this.rest.remove();
    this.root.append(...entries);
    if (this.created === this.count) return;
    this.root.append(this.rest);
    // Observing again reports the new position even if the placeholder is still near the visible part.
    this.observer?.unobserve(this.rest);
    this.observer?.observe(this.rest);
  }

  private fill(near: boolean): void {
    if (this.created === this.count) return;
    const top = this.root.firstElementChild!.getBoundingClientRect().top;
    const perEntry = (this.rest.getBoundingClientRect().top - top) / this.created;
    this.rest.style.height = `${Math.round(perEntry * (this.count - this.created))}px`;
    if (!near) return;
    const wanted = perEntry > 0 ? Math.ceil((this.root.getBoundingClientRect().bottom + GrowingList.MARGIN - top) / perEntry) : 0;
    this.append(Math.max(GrowingList.CHUNK, wanted - this.created));
  }
}

export class Library {
  readonly el: HTMLElement;
  private readonly thumbnails: ThumbnailLoader;
  private readonly list: GrowingList;
  private readonly grid: HTMLDivElement;
  private readonly chips: HTMLDivElement;
  private readonly search: HTMLInputElement;
  private category = "*";
  private catalog: Catalog = { lang: "en", categories: [], items: [] };

  constructor(private readonly host: LibraryHost) {
    this.search = h("input", { class: "isk-input isk-search", type: "search", placeholder: t("lib.search"), "aria-label": t("lib.search") });
    this.search.addEventListener("input", () => this.renderItems());
    this.search.addEventListener("keydown", (e) => {
      if (e.key === "Enter") {
        const first = this.grid.querySelector<HTMLButtonElement>(".isk-lib-item");
        first?.focus();
      }
    });
    this.chips = h("div", { class: "isk-chips", role: "tablist", "aria-label": t("lib.categories") });
    this.grid = h("div", { class: "isk-lib-grid", role: "listbox", "aria-label": t("lib.title") });
    this.thumbnails = new ThumbnailLoader(this.grid);
    this.list = new GrowingList(this.grid, h("div", { class: "isk-lib-rest", "aria-hidden": "true" }));
    this.el = h("section", { class: "isk-library", "aria-label": t("lib.title") },
      h("div", { class: "isk-search-row", html: icon("search", 16) }, this.search), this.chips, this.grid);
  }

  setCatalog(c: Catalog): void {
    this.catalog = c;
    this.search.placeholder = t("lib.search");
    this.renderChips();
    this.renderItems();
  }

  private renderChips(): void {
    const chip = (id: string, label: string) => {
      const b = h("button", { class: `isk-chip ${this.category === id ? "is-active" : ""}`, type: "button", role: "tab", "aria-selected": String(this.category === id) }, label);
      b.addEventListener("click", () => { this.category = id; this.renderChips(); this.renderItems(); });
      return b;
    };
    const used = new Set(this.catalog.items.map((i) => i.category));
    this.chips.replaceChildren(
      chip("*", t("lib.all")),
      chip("fav", t("lib.favourites")),
      ...this.catalog.categories.filter((c) => used.has(c.id)).map((c) => chip(c.id, c.name)),
    );
  }

  /** Marks the item waiting to be placed; the list stays as it is (a rebuild would also swallow double clicks). */
  markPending(): void {
    const id = this.host.pendingId();
    for (const b of this.grid.querySelectorAll<HTMLElement>(".isk-lib-item")) b.classList.toggle("is-pending", b.dataset.item === id);
  }

  renderItems(): void {
    const favs = this.host.favourites();
    const query = this.search.value.trim();
    let ranked: string[] | undefined;
    if (query && this.host.rank) {
      try {
        ranked = this.host.rank(query);
      } catch {
        ranked = undefined;
      }
    }
    const items = ranked ? rankedItems(this.catalog, ranked, this.category, favs) : filterItems(this.catalog, this.search.value, this.category, favs);
    this.thumbnails.clear();
    this.list.show(items.length, (i) => this.entry(items[i], i, items.length));
    if (!items.length) this.grid.append(h("p", { class: "isk-empty" }, this.catalog.items.length ? t("lib.noMatch") : t("lib.empty")));
  }
  private entry(item: CatalogItem, index: number, count: number): HTMLElement {
    const star = h("span", { class: "isk-star", role: "button", tabindex: "-1", html: icon("star", 14) });
    const showStar = () => {
      const fav = this.host.favourites().includes(item.id);
      star.classList.toggle("is-on", fav);
      star.title = fav ? t("lib.unfavourite") : t("lib.favourite");
    };
    showStar();
    star.addEventListener("click", (e) => {
      e.stopPropagation();
      this.host.toggleFavourite(item.id);
      if (this.category !== "fav") { showStar(); return; }
      const top = this.grid.scrollTop;
      this.renderItems();
      this.grid.scrollTop = top;
    });
    const img = h("img", { alt: "", draggable: "false" });
    const b = h("button", {
      class: `isk-lib-item ${this.host.pendingId() === item.id ? "is-pending" : ""}`, type: "button", role: "option", draggable: "true",
      title: `${item.name} – ${t("lib.hint")}`, "aria-label": item.name, "aria-posinset": index + 1, "aria-setsize": count, "data-item": item.id,
    }, h("span", { class: "isk-thumb" }, img), h("span", { class: "isk-lib-name" }, item.name), star);
    this.thumbnails.add(b, img, () => item.thumbnail);
    b.addEventListener("click", () => this.host.startInsert(item));
    b.addEventListener("dblclick", () => this.host.insertNow(item));
    b.addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); this.host.insertNow(item); } });
    b.addEventListener("dragstart", (e) => {
      e.dataTransfer?.setData("text/plain", item.id);
      if (e.dataTransfer) e.dataTransfer.effectAllowed = "copy";
      this.host.dragStart(item);
    });
    b.addEventListener("dragend", () => this.host.dragStart(undefined));
    return b;
  }
}
