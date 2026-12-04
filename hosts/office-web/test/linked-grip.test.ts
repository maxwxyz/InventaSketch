import { describe, expect, it, vi } from "vitest";
import { Engine, Session } from "../src/engine/client";
import { Stage } from "../src/ui/stage";

// SVG decoding and browser nodes are the DOM boundary. Exercise the actual stage pointer/cancel handlers and client.
vi.mock("../src/ui/dom", async (load) => ({
  ...await load<typeof import("../src/ui/dom")>(),
  svgChildren: (svg: string) => [svg],
  s: (tag: string, attrs: object) => ({ tag, attrs }),
}));

const original = { key: "op.op", x: 70, y: 20.4, label: "70 m³/h" };
const moved = { ...original, x: 50, y: 30, label: "50 m³/h" };
const drawing = "<svg><path/><circle/></svg>";

function dragging() {
  const calls: { method: string; preview?: boolean; x: number }[] = [];
  const engine = new Engine({ call(method, json) {
    const args = JSON.parse(json);
    calls.push({ method, preview: args.preview, x: args.x });
    return JSON.stringify({ ok: true, result: args.preview ? { handle: moved, svg: drawing } : { revision: 2 } });
  } });
  const session = new Session(engine, "s");
  const ghost = { replaceChildren: vi.fn() };
  const classList = { toggle: vi.fn(), remove: vi.fn() };
  const stage = Object.assign(Object.create(Stage.prototype), {
    drag: { kind: "grip", id: "chart", grip: original, moved: true },
    host: { session: () => session, apply: vi.fn(), report: (error: unknown) => { throw error; } },
    contentOf: () => ({ classList }), ghost, scale: 1,
    guides: { replaceChildren: vi.fn() }, overlay: { replaceChildren: vi.fn() }, partLayer: { style: {} },
    svg: { hasPointerCapture: () => false }, gripThrottle: { cancel: vi.fn() },
    clearCoupling: vi.fn(), drawHalo: vi.fn(), drawOverlay: vi.fn(), hideScaleLabel: vi.fn(), showScaleLabel: vi.fn(),
    toPage: (x: number, y: number) => ({ x, y }),
  });
  stage.showGrip("chart", original, { x: 50, y: 30 }, { x: 50, y: 30 });
  return { calls, classList, ghost, stage };
}

describe("linked chart operating-point drag", () => {
  it("shows the calculated chart and marker, then commits only the final pointer position", () => {
    const { calls, classList, ghost, stage } = dragging();
    expect(ghost.replaceChildren.mock.lastCall?.[0]).toBe(drawing);
    expect(classList.toggle).toHaveBeenCalledWith("isk-grip-source", true);
    expect(stage.showScaleLabel).toHaveBeenCalledWith("50 m³/h", { x: 50, y: 30 });
    expect(stage.host.apply).not.toHaveBeenCalled();
    stage.onUp({ clientX: 49, clientY: 30, pointerId: 1 });
    expect(calls).toEqual([{ method: "moveHandle", preview: true, x: 50 }, { method: "moveHandle", x: 49 }]);
    expect(stage.host.apply).toHaveBeenCalledExactlyOnceWith({ revision: 2 }, true);
    expect(classList.remove).toHaveBeenCalledWith("isk-grip-source");
  });

  it("restores the saved drawing on cancel and ignores a delayed preview", () => {
    const { calls, classList, ghost, stage } = dragging();
    stage.cancelDrag();
    stage.showGrip("chart", original, { x: 40, y: 35 }, { x: 40, y: 35 });
    expect(calls).toEqual([{ method: "moveHandle", preview: true, x: 50 }]);
    expect(stage.host.apply).not.toHaveBeenCalled();
    expect(ghost.replaceChildren.mock.lastCall).toEqual([]);
    expect(classList.remove).toHaveBeenCalledWith("isk-grip-source");
    expect(stage.partLayer.style.visibility).toBe("");
  });
});
