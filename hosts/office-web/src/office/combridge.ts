// Bridge to the PowerPoint COM add-in when the editor runs inside its WebView2 task pane (sidebar.html).
// The COM add-in owns the slide: it draws units natively from their model payloads (freeforms, arrowheads, hatch
// lines) and reports the selected InventaSketch unit back. Same public surface as SlideSync, so the App does not care.

import type { Session } from "../engine/client";
import type { CheckThresholds, DrawCapabilities, EditorState, PlanUnit } from "../engine/types";
import type { HostCapabilities } from "./capabilities";
import { liveRedrawIds } from "./sync";

export interface ComSyncBridge {
  postMessage(message: unknown): void;
  addEventListener(type: "message", listener: (e: { data: unknown }) => void): void;
}

declare global {
  interface Window {
    chrome?: { webview?: ComSyncBridge };
  }
}

export function comBridge(): ComSyncBridge | undefined {
  return typeof window !== "undefined" ? window.chrome?.webview : undefined;
}

/** Everything the COM add-in can do natively (it re-renders from payloads with the full C# engine). */
export const comCapabilities: HostCapabilities = { office: true, tags: true, shapes: true, selection: true, groups: true, rotation: true, svg: true };
export const comDraw: DrawCapabilities = { freeform: true, arrowheads: true, patternFill: false, rotation: true, svg: true, shapes: true };

export interface ComSyncHost {
  session(): Session;
  adopt(state: EditorState, reason: "loaded" | "native-edit" | "settings"): void;
  report(error: unknown): void;
  /** Modules hidden in the COM add-in ("Show and hide modules"): the sidebar library hides them too. */
  hideModules?(moduleIds: string[]): void;
}

/** Messages from the COM add-in. */
type FromHost =
  | { type: "selection"; context: string; unitId: string; payload: string; checkThresholds?: CheckThresholds | null }
  | { type: "present"; context: string; unitIds: string[]; checkThresholds?: CheckThresholds | null }
  | { type: "hiddenModules"; ids: string[] }
  | { type: "ack"; id: number; ok: boolean; error?: string };

export class ComSync {
  readonly units = new Map<string, string[]>();
  /** Every unit that came from or went to the slide, with its objects in the editor (for removals on the slide). */
  private readonly known = new Map<string, string[]>();
  lastNotes: string[] = [];
  private next = 1;
  private readonly waiting = new Map<number, { context?: string; write: boolean; resolve: () => void; reject: (e: Error) => void }>();
  private context?: string;
  private limits?: CheckThresholds;

  constructor(private readonly h: ComSyncHost, private readonly bridge: ComSyncBridge) {
    bridge.addEventListener("message", (e) => this.receive(e.data as FromHost));
    bridge.postMessage({ type: "ready" });
  }

  get writingNow(): boolean {
    return [...this.waiting.values()].some((request) => request.write && request.context === this.context);
  }

  async scheduleThresholds(checkThresholds: CheckThresholds): Promise<void> {
    const context = this.context;
    await this.send({ type: "checkThresholds", checkThresholds });
    if (this.context === context) this.limits = checkThresholds;
  }

  /** Draws the given objects (default: all) on the current slide as new units. */
  async insert(ids?: string[]): Promise<PlanUnit[]> {
    const plan = this.h.session().drawPlan(ids && ids.length ? ids : undefined, comDraw);
    const context = this.context;
    await this.send({ type: "units", units: plan.units.map((u) => ({ id: u.id, payload: u.payload })), remove: [] });
    if (this.context !== context) return plan.units;
    for (const u of plan.units) { this.units.set(u.id, u.objectIds); this.known.set(u.id, u.objectIds); }
    this.lastNotes = plan.units.flatMap((u) => u.notes);
    return plan.units;
  }

  /**
   * After an edit: redraw the tracked units touched by it (changed objects and their dependents, like SlideSync) with the
   * newest state; without change information every tracked unit. Units whose objects are all gone leave the slide.
   */
  async scheduleLive(state: EditorState): Promise<void> {
    if (this.units.size === 0) return;
    const existing = new Set(state.objects.map((o) => o.id));
    const touched = state.changed === undefined ? undefined : new Set([...state.changed, ...(state.dependents ?? [])]);
    const ids = liveRedrawIds(this.units, existing, touched);
    const plan = ids.length ? this.h.session().drawPlan(ids, comDraw) : { units: [] as PlanUnit[] };
    if (touched && plan.units.length === 0 && [...this.units.values()].every((objs) => objs.some((id) => existing.has(id)))) return;
    const fresh = new Set(plan.units.map((u) => u.id));
    const redrawn = new Set(ids);
    // Replaced: units that were redrawn under another id, and units without any remaining object.
    const remove = [...this.units.entries()]
      .filter(([u, objs]) => !fresh.has(u) && (objs.some((id) => redrawn.has(id)) || !objs.some((id) => existing.has(id))))
      .map(([u]) => u);
    const context = this.context;
    await this.send({ type: "units", units: plan.units.map((u) => ({ id: u.id, payload: u.payload })), remove });
    if (this.context !== context) return;
    for (const r of remove) { this.units.delete(r); this.known.delete(r); }
    for (const u of plan.units) { this.units.set(u.id, u.objectIds); this.known.set(u.id, u.objectIds); }
  }

  /** Starts insert-at-pointer on the slide for a library item (handled by the COM add-in). */
  place(itemId: string): void {
    void this.send({ type: "place", itemId }).catch((e) => this.h.report(e));
  }

  /** The COM add-in pushes the selection; nothing to poll. */
  loadSelection(): Promise<void> {
    return Promise.resolve();
  }

  private receive(msg: FromHost): void {
    try {
      if (msg.type === "ack") {
        const w = this.waiting.get(msg.id);
        this.waiting.delete(msg.id);
        if (w) msg.ok ? w.resolve() : w.reject(new Error(msg.error ?? "COM add-in error"));
        return;
      }
      if ((msg.type === "present" || msg.type === "selection") && msg.context !== this.context) {
        this.context = msg.context;
        this.dropMissing(new Set());
      }
      if (msg.type === "selection" && msg.payload && !this.writingNow) {
        if (msg.checkThresholds !== undefined) this.limits = msg.checkThresholds ?? undefined;
        const st = this.h.session().importCompact(msg.payload, this.limits);
        this.units.clear();
        this.units.set(msg.unitId, st.selection);
        this.known.set(msg.unitId, st.selection);
        this.h.adopt(st, "loaded");
        return;
      }
      if (msg.type === "present" && !this.writingNow) {
        if (msg.checkThresholds !== undefined) {
          const changed = JSON.stringify(this.limits ?? null) !== JSON.stringify(msg.checkThresholds);
          this.limits = msg.checkThresholds ?? undefined;
          if (changed) this.h.adopt(this.h.session().hostThresholds(msg.checkThresholds), "settings");
        }
        this.dropMissing(new Set(msg.unitIds));
      }
      if (msg.type === "hiddenModules") this.h.hideModules?.(msg.ids);
    } catch (e) {
      this.h.report(e);
    }
  }

  /**
   * Units deleted on the slide (PowerPoint's own Delete, cut, undo) leave the editor too. Only objects that came from
   * or went to the slide are affected; drafts that were never placed stay.
   */
  private dropMissing(present: Set<string>): void {
    const missing = [...this.known.keys()].filter((id) => !present.has(id));
    if (missing.length === 0) return;
    const existing = new Set(this.h.session().state(false).objects.map((o) => o.id));
    const objects = missing.flatMap((id) => this.known.get(id) ?? []).filter((id) => existing.has(id));
    for (const id of missing) { this.known.delete(id); this.units.delete(id); }
    if (objects.length > 0) this.h.adopt(this.h.session().remove(objects), "native-edit");
  }

  private send(message: Record<string, unknown>): Promise<void> {
    const id = this.next++;
    return new Promise<void>((resolve, reject) => {
      this.waiting.set(id, { context: this.context, write: message.type !== "place", resolve, reject });
      try { this.bridge.postMessage({ ...message, id, context: this.context }); }
      catch (e) { this.waiting.delete(id); reject(e); }
    });
  }
}
