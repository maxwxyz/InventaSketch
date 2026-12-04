import { describe, expect, it } from "vitest";
import { barLabel, hasIcon, icon, iconPath, needsLabel } from "../src/ui/icons";
import core from "../../../src/InventaSketch.Core/Modules.cs?raw";
import painter from "../../powerpoint-com/InventaSketch.AddIn/OnSlide/IconPainter.cs?raw";

// No Node type declarations in this project (see webspace.test.ts): Node modules are loaded dynamically.
interface NodeFs {
  existsSync(path: string): boolean;
  mkdirSync(path: string, options?: { recursive: boolean }): void;
  writeFileSync(path: string, data: string | Uint8Array): void;
}
const load = (name: string) => import(/* @vite-ignore */ name);
const { existsSync, mkdirSync, writeFileSync } = (await load("node:fs")) as NodeFs;

// The engine sends abstract icon ids (InventaSketch.Core.IconIds); the task pane must draw every one of them.
describe("icons", () => {
  const ids = [...core.matchAll(/public const string \w+ = "((?:view|cmd|head|size|line|course|mach|hub|shape|fill|route|wall|qty|text|curve|travel|phase)-[a-z0-9-]+)"/g)].map((m) => m[1]);

  it("finds the IconIds vocabulary", () => {
    expect(ids.length).toBeGreaterThan(150);
  });

  it.each(ids)("has a pictogram for %s", (id) => {
    expect(hasIcon(id)).toBe(true);
  });

  // The F3 pictograms are defined once and copied into both hosts: the COM add-in's SharedPaths must match exactly.
  it("draws the shared pictograms exactly like the COM add-in", () => {
    const shared = [...painter.matchAll(/\["([a-z0-9-]+)"\] = "([^"]+)",/g)].map((m) => [m[1], m[2]] as const);
    expect(shared.length).toBeGreaterThan(60);
    for (const [id, d] of shared) expect(iconPath(id), id).toBe(d);
  });

  it("shows label-only and step pictograms as text", () => {
    expect(needsLabel("cmd-toggle")).toBe(true);
    expect(needsLabel("cmd-count-more")).toBe(true);
    expect(needsLabel("cmd-name")).toBe(false);
    expect(barLabel("Next arrowhead style")).toBe("Arrowhead style");
    expect(barLabel("Thicker wall (240 mm)")).toBe("Thicker wall");
    expect(barLabel("Zwischen Kurven schraffieren lassen")).toHaveLength(22);
  });

  // Contact sheets for review. Check each label in the band between its two pictograms.
  it("writes a contact sheet", async () => {
    const cellWidth = 96;
    const cellHeight = 64;
    const cols = 10;
    const sheet = (bg: string, ink: string) => {
      const rows = Math.ceil(ids.length / cols);
      const cells = ids.map((id, i) => {
        const center = ((i % cols) + 0.5) * cellWidth;
        const y = Math.floor(i / cols) * cellHeight;
        const svg = icon(id, 24).replace("<svg ", `<svg x="${center - 12}" y="${y + 6}" `);
        return `${svg}<text x="${center}" y="${y + 41}" font-size="6.5" text-anchor="middle" fill="${ink}" font-family="sans-serif">${id}</text>`
          + icon(id, 16).replace("<svg ", `<svg x="${center - 8}" y="${y + 47}" `);
      }).join("");
      return `<svg xmlns="http://www.w3.org/2000/svg" width="${cols * cellWidth}" height="${rows * cellHeight}" style="color:${ink}"><rect width="100%" height="100%" fill="${bg}"/>${cells}</svg>`;
    };
    mkdirSync("test-results/ui-renders", { recursive: true });
    const { Resvg } = (await load("@resvg/resvg-js")) as typeof import("@resvg/resvg-js");
    const { env } = (await load("node:process")) as { env: Record<string, string | undefined> };
    // Load only the label font on standard desktops and runners. Other installations use font discovery.
    const labelFont = [
      [`${env.WINDIR ?? "C:/Windows"}/Fonts/arial.ttf`, "Arial"],
      ["/System/Library/Fonts/Supplemental/Arial.ttf", "Arial"],
      ["/System/Library/Fonts/Helvetica.ttc", "Helvetica"],
      ["/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "DejaVu Sans"],
    ].find(([file]) => existsSync(file));
    const font = labelFont && { loadSystemFonts: false, fontFiles: [labelFont[0]], sansSerifFamily: labelFont[1], defaultFontFamily: labelFont[1] };
    const zoom = 2;
    for (const [name, bg, ink] of [["light", "#ffffff", "#282828"], ["dark", "#1f1f1f", "#e8e8e8"]]) {
      const svg = sheet(bg, ink).replaceAll("currentColor", ink);
      writeFileSync(`test-results/ui-renders/icons-${name}.svg`, svg);
      const rendered = new Resvg(svg, { font, fitTo: { mode: "zoom", value: zoom } }).render();
      writeFileSync(`test-results/ui-renders/icons-${name}.png`, rendered.asPng());
      const { pixels, width } = rendered;
      const background = parseInt(bg.slice(1, 3), 16);
      for (const [index, id] of ids.entries()) {
        const left = (index % cols) * cellWidth * zoom;
        const top = (Math.floor(index / cols) * cellHeight + 34) * zoom;
        let labelPixels = 0;
        for (let y = top; y < top + 10 * zoom; y++) {
          for (let x = left; x < left + cellWidth * zoom; x++) {
            if (Math.abs(pixels[(y * width + x) * 4] - background) >= 16) labelPixels++;
          }
        }
        expect(labelPixels, `${name} label: ${id}`).toBeGreaterThan(20);
      }
    }
  });
});
