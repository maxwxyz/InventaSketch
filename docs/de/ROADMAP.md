# Roadmap

> Deutsche Übersetzung. Maßgeblich ist die englische Fassung: [ROADMAP.md](../../ROADMAP.md).

> Statuswerte: **ausgeliefert** (getestet und dokumentiert), **in Arbeit**, **geplant**, **vorgeschlagen**, **blockiert**.
> Detaillierter Umfang je Modul: [Spezifikation](product/specification.md). Englisch: [ROADMAP.md](../../ROADMAP.md).

## Release-Abnahme für 0.1

Die [Kriterien für die erste Veröffentlichung](product/specification.md#12-erfolgskriterien-erste-öffentliche-version) umfassen die Zeit für eine Getriebeskizze, native Bearbeitung, eine monochrome technische Abbildung und das Bearbeiten derselben Datei in mehreren Hosts. Die drei COM-Szenarien laufen in Windows PowerShell gegen den installierten Kandidaten. PowerPoint muss vor dem Start geschlossen sein.

```powershell
.\tests\powerpoint-com\Invoke-IskScenarios.ps1 -Name release-gearbox,release-figure,release-roundtrip
```

Der Windows-Desktop-Lauf vom 04.12.2026 bestand alle 22 Prüfungen. Die Getriebeskizze dauerte bei skriptgesteuerter Bedienung 11,5 Sekunden (8 Prüfungen). Abbildungsexport und Speicherrundlauf bestanden je 7 Prüfungen.

- `release-gearbox` misst das skriptgesteuerte Platzieren der geforderten zwei Wellen, vier Zahnräder, vier Lager, des Leistungsflusspfeils und der Beschriftungen. Es prüft Zahnradpaare, Lage der Bauteile auf den Wellen und den Wechsel zur Seitenansicht. Für das Ein-Minuten-Bedienziel ist zusätzlich die Zeit eines Benutzers zu messen.
- `release-figure` erstellt eine Abbildung mit gekrümmter Bezugszeichenlinie und Schraffur, führt das EPA-Profil aus, schaltet die Folie im Menüband auf Schwarzweiß und exportiert SVG, PDF und PNG. Die PNG-Prüfung untersucht Stichproben auf verbliebene Farbe.
- `release-roundtrip` kopiert einen bearbeitbaren Widerstand auf eine andere Folie und öffnet die `.pptx` zweimal erneut. Der erweiterte Lauf bestand alle zwölf Prüfungen, einschließlich der gespeicherten Modellschlüssel, Segmentlängen und unabhängigen Werte 2 A und 3 A.
- **Bearbeitbare Kopien auf unterschiedlichen Folien.** Kopien behalten ihre Engine-Verweise und erhalten eigene Schlüssel in den Dokumenteigenschaften. PowerPoint unter Windows speicherte einen Widerstand mit 2 A und seine Kopie mit 3 A. Impress las beide Werte, änderte die Kopie auf 4 A und öffnete die gespeicherte PPTX erneut. Das Original blieb bei 2 A. Dabei ließ sich in PowerPoint für Windows eine Office.js-Grenze von 255 Zeichen je Texteigenschaft nachweisen. COM und LibreOffice speichern Modelle jetzt in Abschnitten von höchstens 255 Zeichen. Impress wandelt beim Speichern auch die Eigenschaften unveränderter älterer Modelle um.
- Unter Windows zeigte PowerPoint mit aktiviertem COM-Add-in einen nativen InventaSketch-Reiter. Bei deaktivierter COM-Registrierung erschien ein Web-Reiter. Das Web-Add-in fügte ein Zahnrad aus seinem Katalog mit 1.790 Einträgen ein. Nach dem Duplizieren der Folie und dem Speichern enthielten beide Folien jeweils 256 benannte native Teile. Der Office.js-Aufgabenbereich las auch die beiden aus Impress zurückgegebenen Widerstände mit 2 A und 4 A. Für PowerPoint im Browser und auf dem Mac stehen eigene Abnahmen aus. [Host-Fähigkeitsmatrix](hosts/capability-matrix.md)
- Die installierte LibreOffice-Erweiterung bestand in Impress, Draw und Calc jeweils 145 Headless-Prüfungen unter Ubuntu 24.04 (LibreOffice 24.2.7.2) und macOS 15 auf Apple Silicon (26.2.7.2). Unter Windows (26.8.3.1) bestanden 153 Prüfungen, darunter acht mit der PowerPoint-Austauschdatei. Diese erfassten das unveränderte ältere Original, die unabhängig bearbeitete Kopie und das erneute Öffnen der gespeicherten Dateien. [Berichte für Linux und macOS](https://github.com/maxwxyz/InventaSketch/actions/runs/47373030633)
- Zurück in PowerPoint für Windows las das COM-Add-in unmittelbar nach der Folienauswahl 2 A und 4 A aus der Rückdatei. Es änderte den zweiten Widerstand auf 5 A und öffnete die gespeicherte Kopie mit 2 A und 5 A erneut. Der Test kontrollierte beide Modelle zusätzlich direkt in der Datei. Reproduzierbar mit `tests/powerpoint-com/Invoke-IskReturnedCopy.ps1` und der von Impress zurückgegebenen PPTX.

## Phase 0 – Grundlagen (in Arbeit)

| Punkt | Ergebnis | Status |
|---|---|---|
| Recherche | Zeichnungsvorschriften der Ämter (DPMA/EPA/PCT/USPTO), Werkzeuglandschaft, Host-APIs | ausgeliefert ([docs/en/research](../en/research/); deutsche Kurzfassung: [research/README.md](research/README.md)) |
| Repository & Governance | README EN/DE, Lizenz, ADRs, Regeln für Beiträge, CI | in Arbeit |
| Engine-Kern | Modell, Geometrie, Primitive, Einrasten, Schraffur, Bearbeitungen/Rückgängig, JSON, SVG | implementiert und durch das Core-Testprojekt abgedeckt |
| Modulvertrag | `IModule`, `ObjectType`, Ansichten, Parameter, Ankerpunkte, Aktionen, Bibliothek | in Arbeit |

## Phase 1 – Quick-Sketch-MVP

| Punkt | Ergebnis | Status |
|---|---|---|
| Annotation-Modul | Pfeile, Bezugslinien, Bemaßungen, Text, Schraffur, Klammern, Mechanik-Symbole, Flussdiagramm-Grundformen | in Arbeit |
| Mechanical-Modul | Zahnräder (Stirnrad/Hohlrad/Kegelrad/Schnecke/Zahnstange/Planetensatz/Differenzial), Wellen, Wälzlager, Kupplungen, Verbindungselemente, Federn; Ansichten Getriebeschema/Seite/Schnitt/axial/Verzahnung | in Arbeit |
| Modul Abbildungen | Bezugszeichen, Nummerierungsschema, Bezugszeichenliste, Amtsprofile, Vorabprüfung (Preflight), monochromer Export | in Arbeit |
| Engine-API | JSON-Fassade, Sitzungen, Treffertest, Einrasten, Kontextaktionen, Host-Zeichenpläne | in Arbeit |
| Web-Add-in | WebAssembly-Engine, Vorschau-Editor in der Seitenleiste, Bibliothek, Eigenschaftenbereich, Kreismenü, schwebende Leiste, Schreiber für native Formen | in Arbeit |

**Abschlusskriterien:** Ein zweistufiges Getriebe und eine technische Abbildung lassen sich im Seitenleisten-Editor ohne
Zahleneingabe erstellen, in PowerPoint (Web) einfügen und als SVG exportieren; alle Tests grün.

## Phase 2 – PowerPoint-COM-Add-in (Windows)

Registrierung pro Benutzer ohne Administratorrechte; Menüband; native Formen über COM (Freiform, Pfeilspitzen,
Musterfüllung, Verbinder); Interaktion auf der Folie (Eingabe-Hooks + geschichtetes Overlay-Fenster): Einfügen am
Mauszeiger, Einrast-Hilfslinien, schwebende Leiste, Kreismenü; Aufgabenbereich in der Seitenleiste; Metadaten in Tags +
Dokumenteigenschaften; COM-Vorrang verifiziert. Status: **weitgehend fertig** (20.11.2026, alles in PowerPoint 16.0 geprüft): natives Einfügen,
Einfügen am Mauszeiger, semantisches Fangen (Verschieben, Skalieren um die Mitte, Drehen), Zweipunkt-Werkzeug,
Punktbearbeitung und Rahmenauswahl von Punkten, Verankern, Kreismenü (8 Einträge, Einfügen/Typ/Beschriftung/Mehr) und
schwebende Leiste mit abstrakten Symbolen, Text bearbeiten, Menüband wie Slidemax (Struktur, Werkzeuge, Beschriftung,
Farbe, Text, Layout, Elemente, Extras), native Formatierung im Modell, Schwarz-Weiß, Datenexporte,
Seitenleisten-Editor mit Live-Synchronisation, Installationspaket. Dunkles Office: Leiste, Kreismenü und
Piktogramme in beiden Designs gerendert und geprüft (21.11.2026). Der COM-Vorrang vor dem Web-Add-in
(`EquivalentAddins`) wurde am 04.12.2026 in PowerPoint für Windows verifiziert.

## Phase 3 – LibreOffice-Erweiterung

Python-UNO-`.oxt` + .NET-Engine-Prozess; Impress/Draw/Calc; native Formen und Schraffuren; Seitenleisten-Panel;
Interaktion auf der Zeichenfläche; Pakete für Windows/Linux/macOS. Status: **in Arbeit** (Phase 1: Einfügen nativer
Formen aus dem Engine-Prozess; aus dem LibreOffice-Host von Slidemax übernommen). Modellaustausch mit dem
PowerPoint-COM-Add-in über den Dokumentspiegel `ISK_MODEL_<id>`/`ISK_BOUNDS_<id>` am 20.11.2026 in beide Richtungen
verifiziert (.pptx). Am 04.12.2026 las der Office.js-Aufgabenbereich unter Windows über diesen Spiegel unabhängige
Kopien aus einer Impress-PPTX. Für ältere Zeichnungen, die nur PowerPoint-Präsentations-Tags enthalten, braucht
LibreOffice die Dokumenteigenschaften.

## Phase 4 – Kinematik und erweiterte Mechanik

2D-Constraint-Solver, Koppelgetriebe, Gelenkgrenzen, Simulation durch Ziehen, Geisterbilder (Ghosting), Animation als
Folienfolge; Modul Technische Mechanik; verknüpfte Mehrfachansichten. Status: **in Arbeit** – Kinematik-Modul am
20.11.2026 ausgeliefert (Gelenke, Glieder, Mechanismen mit geschlossener Schleifenlösung, Zwischenlagen, Bahnen,
Freiheitsgrad); Animation als Folienfolge mit Morph am 20.11.2026 erledigt (COM); offen: interaktives Ziehen zur Simulation, Animation im Web-Add-in.

## Phase 5 – Elektrotechnik, Elektronik, elektrische Maschinen

Symbole, Leitungen mit Pins/Verbindungspunkten, Netze, Busse, ERC-Grundlagen, Hausinstallation, Leiterplatten-Illustration,
Maschinenquerschnitte (PMSM, EESM, ASM, SRM, Axial-/Radialfluss). Status: **weitgehend fertig** – Elektro- und
Maschinen-Modul am 20.11.2026 ausgeliefert, inkl. Netzlisten-Export und einer Grundprüfung (offene Pins, lose Leitungsenden, Kurzschlüsse).

## Phase 6 – Systeme und Erweiterung der Fachgebiete

Implementierte Fachgebiete umfassen Automotive/ADAS/HMI, Architektur, Diagramme, Karten, Fluidtechnik, Charts, Verfahrens- und Wärmetechnik, Robotik, Energie, Gebäudetechnik, Optik und Schaltanlagen. Die [Modulhandbücher](modules/) beschreiben die umgesetzten Typen und Exporte. Chemie ist weiterhin ein Vorschlag.

## Phase 7 – Erweiterte Plattform

Varianten und Vergleich (Diff), Synchronisation mehrerer Ansichten, Konturerkennung in Bildern und Schraffur
importierter Bilder, PDF/TIFF-Exportprofile, Benutzerbibliotheken, Automatisierung. Status: **vorgeschlagen**.

Fachexporte je nach Auswahl/Typ (erste Exporter am 20.11.2026: Stückliste CSV, Verbindungsgraph Mermaid/GraphML,
Netzliste CSV, Bericht der elektrischen Regelprüfung, Bezugszeichenliste; als Nächstes): Zahnrad- und Getriebetopologiedaten (REXS wo machbar), kinematische
Ketten, Netz- und Verbindungslisten für Schaltpläne und E/E-Verschaltung (KiCad/SPICE), Ratsnest/Airwires,
Kabelbaumlisten, Stücklisten (CSV/Excel), Bezugszeichenlisten, Diagrammstrukturen (GraphML/Mermaid) – als
Export-Erweiterungspunkte der Module.

## Plan 24.11.2026: UI/UX-Konzept und Plan-Review

Rückmeldung des Maintainers am 24.11.2026: Das Einfügen-„+“, das Vorschaubilder an die Leiste hängt, ist kein gutes UI
und klappt nicht bei allen Elementen; Spiegeln/Drehen erscheinen auch, wo sie nichts ändern; eine Mehrfachauswahl
bekommt nur das native PowerPoint-Format; ganze Baugruppen (Getriebe, Hausinstallation) sollen zwischen Drauf-, Seiten-
und Vorderansicht wechseln, ohne dass sich der Mechanismus ändert. Reihenfolge: Konzept und Findings zuerst in COM
umsetzen, dann Web, dann LibreOffice.

### UX-Regeln (verbindlich für alle Hosts)

1. **Nur was im Kontext Sinn ergibt.** Ein Knopf erscheint nur, wenn er für dieses Element etwas bewirkt: Ansichten nur
   bei mehr als einer, Spiegeln/Drehen nur, wenn die Zeichnung in dieser Richtung nicht symmetrisch ist (`Symmetry`, aus
   der gezeichneten Geometrie samt Pfeilspitzen berechnet), Zerlegen nur bei zerlegbaren Teilen, Bewegen nur bei
   beweglichen Teilen, F nur bei Koppelgetrieben.
2. **Klein, feste Reihenfolge, Piktogramme zuerst.** Ansichten | Auswahl (Linienart, Spitzen, Stil) | bis zu fünf
   Elementaktionen | Anbauen, Einfügen, Baugruppe, Bewegen, Zerlegen | Transformationen | Duplizieren, Löschen.
   Piktogramme mit Tooltip (Tastenkürzel im Tooltip), Text nur für Werte, die ihn brauchen (1:50, F = 1, Schalter ohne
   sprechendes Piktogramm). Die Leiste wächst nie mit Inhalt (keine Vorschaubildreihen).
3. **Ein Einfügeweg.** Einfügen-Knopf, Kreismenü und Strg+Leertaste öffnen dasselbe Einfügefeld am Zeiger: zuerst, was
   zur Auswahl passt (an seinen Platz gesetzt), dann zuletzt Verwendetes; Tippen durchsucht die ganze Bibliothek (beide
   Sprachen, Umlaute gleichwertig, Ansicht der Auswahl bevorzugt). Ein Anbau-„+“ auf der Folie öffnet dasselbe Feld am
   „+“ mit den dort andockenden Teilen zuerst.
4. **Mehrfachauswahl hat eine eigene Leiste.** Eine Ansicht für alle, Mitten auf eine Zeile/Spalte, gleichmäßig
   verteilen, Bezugszeichen neu nummerieren – jeweils nur, wenn es etwas ändert (`Arrange`); das native
   PowerPoint-Format bleibt verfügbar.
5. **Baugruppen sind Bürger erster Klasse.** „Baugruppe auswählen“ wählt alle gekoppelten Teile; der Ansichtswechsel
   einer ausgewählten Baugruppe hält Eingriffe, Wellen und Achsabstände (`AssemblyViews`); ein Teil behält seinen
   Teilkreis in jeder Ansicht.
6. **Das Ergebnis schon beim Ziehen zeigen.** Gekoppelte Nachbarn (kämmende Räder, Riemen, Wellen am Motor) erscheinen
   beim Ziehen und Skalieren in einer zweiten Farbe, bevor man loslässt.
7. **Überall dieselben Gesten.** Griffe: Ecken/Kanten skalieren, runder Griff dreht, „+“ an Enden und Ports baut an,
   Doppelklick bearbeitet Text, Alt setzt das Einrasten aus, Shift rastet in 15°, Esc bricht ab; Tasten R, X, Y,
   Strg+D, Shift+F10.
8. **Wenig Text, zweisprachig.** Jede Beschriftung und jeder Tooltip zweisprachig; Tooltips sagen, was passiert, nicht
   wie es funktioniert.

### Review des Plans (24.11.2026)

- Seit 21.11.2026 in COM erledigt: Linien-Sprache, Anbau-Griffe, Koppelgetriebe und Getriebezüge aus Einzelteilen und
  live bewegt, Zerlegen vordefinierter Getriebe (seit 25.11.2026 auch Kurvengetriebe), Einfügen per Tippen, Live-Vorschau der Kopplung,
  kontextbezogene Leiste, Leiste für Mehrfachauswahl, Ansichtswechsel von Getriebezügen, PowerPoint-UI-Szenarien
  (`tests/powerpoint-com`).
- Erledigt am 24.11.2026 (Engine, alle Hosts über die Bibliothek): Modul Diagramme/Kennlinien (`chart.*`, 25 Elemente,
  docs/de/modules/charts.md) und die fehlenden Mechanik-Elemente (Gewindetriebe mit Mutter auf der Spindel, Freilauf,
  Wandler, Parksperre, CVT, Well- und Zykloidgetriebe, Getriebegehäuse mit Lagersitzen, Ölwanne;
  docs/de/modules/mechanical-drives.md). Dort offen: Wirkungsgradkennfelder aus Messrastern, Flächendiagramme (Polardiagramme
  und Histogramme erledigt 26.11.2026), eine zweite y-Achse für eigene Daten; „um die Auswahl einfügen“ für Gehäuse.
- Seitdem in COM erledigt: Kegelradpaare in der Kopplung, Zerlegen von Schema-Planetensätzen (über die Stirnansicht),
  Fangbeschriftungen, Tab durch Baugruppen, Format übertragen für Semantik, Koppelkurven selbst gebauter Ketten,
  Strg+Leertaste ohne Auswahl, Anbau-„+“ und „Ändern in“ im Einfügefeld.
- Inzwischen in COM erledigt: Zerlegen von Kurvengetrieben in eine Kurvenscheibe als Einzelteil und einen
  Stößel-Gleitstein (25.11.2026); Differentiale zerfallen seit 25.11.2026 in Korb, Achswellen- und Ausgleichsräder, Ansichtswechsel für Haustechnik (Grundriss ↔
  Schnitt ↔ Strangschema). Zwischenlagen und Koppelkurven selbst gebauter Ketten sind erledigt (24.11.2026); explizite
  Gelenkgrenzen sind erledigt (Anschläge an Gestelldrehpunkten, 25.11.2026).
- Web: am 24.11.2026 auf den COM-Stand der UI/UX-Runde gebracht (Spiegeln/Drehen nur mit Wirkung, Einfügefeld mit
  Strg+Leertaste, passende Teile an ihrem Platz, Leiste für Mehrfachauswahl, Baugruppe auswählen, Fangbeschriftung,
  Koppelkurve, F = n und Zerlegen; Engine-Methoden `search`, `transformEffect`, `arrangeOptions`/`arrange`,
  `assembly`, `trace`/`drawTrace`, `insertFitting`, `explode`, `dof`). Noch nicht in PowerPoint im Web geprüft (braucht
  das Entwicklerzertifikat auf dem Rechner des Maintainers). Seitdem auch im Web: Anbau-„+“ auf der Bühne mit
  Wellenziehen (Vorschau aus `buildStretchPreview`), Live-Vorschau der Kopplung, Zwischenlagen, Maß zwischen zwei Teilen,
  Bewegungsmodus (Getriebezüge und vordefinierte Getriebe drehen, selbst gebaute Koppelgetriebe ziehen; Engine
  `motionInfo`/`motionPreview`/`motionTurn`/`motionDrag`, das Ziehen rechnet von seinem letzten Schritt weiter)
  und die Bibliothekssuche mit der Rangfolge der Engine (24./25.11.2026).
- LibreOffice (25.11.2026): dieselbe Engine-API im Seitenleisten-Deck – Bibliotheks-Panel mit der Engine-Suche
  (passende Teile zuerst, zuletzt Verwendetes), Auswahl-Panel mit kontextbezogenen Knöpfen (Ansichtsliste,
  Spiegeln/Drehen nur mit Wirkung, Anbau-Ports, Getriebezug um einen getippten Winkel drehen, Koppelkurve,
  Zwischenlagen, Baugruppe auswählen, Zerlegen) und den Operationen für Mehrfachauswahl aus `arrangeOptions`;
  Bearbeitungen laufen in einer Seitensitzung über alle Einheiten der Seite, ein Rückgängig-Schritt
  (docs/de/hosts/libreoffice.md). Ohne Overlay auf der Arbeitsfläche nicht möglich: Ziehen mit Einrasten,
  Live-Vorschau der Kopplung, Anbau-„+“ auf der Fläche, Bewegen durch Ziehen, Kreismenü, Strg+Leertaste.

### Review am Ende des 24.11.2026 und nächste Schritte

**Heute erledigt:** Die UX-Regeln oben sind in COM umgesetzt (geprüft mit 16 PowerPoint-UI-Szenarien in
`tests/powerpoint-com`) und im Web-Host (Unit-Tests und Browserprüfung). Neue Module: Diagramme/Kennlinien,
technische Gebäudeausrüstung; neue Mechanik-Elemente; Stückliste; Maß zwischen Teilen; Zwischenlagen und Koppelkurven;
Zerlegen über eine andere Ansicht; Kegelradpaare koppeln; Einfügefeld überall; kompakte Leiste (ein Ansichts-Chip ab
mehr als drei Ansichten, Bewegen nur, wo es etwas zeigt); Suchen & Einfügen im Menüband.

**Plan-Review – was sich am Plan ändert:**
- *Baugruppen sind die Arbeitseinheit.* Ansichtswechsel, Baugruppe auswählen, Zerlegen, Stückliste und die Leiste
  für Mehrfachauswahl arbeiten auf Baugruppen; neue Funktionen sollten das auch (Varianten/Zustände, Animation von
  Getriebezügen als Folien).
- *Ein Einfügeweg überall* hat die Paletten in der Leiste ersetzt; dasselbe Feld sollte auch die Bibliothekssuche der
  Seitenleiste bedienen.
- *Prüfung:* Jede sichtbare COM-Funktion bekommt ein Szenario; vor größeren Merges läuft die ganze Suite (etwa
  35 Minuten, Maus belegt).

**Als Nächstes, in dieser Reihenfolge:**
1. Web: Prüfung in PowerPoint im Web, sobald der Maintainer das Entwicklerzertifikat installiert hat (alle
   COM-Funktionen der UI/UX-Runde einschließlich Bewegungsmodus sind umgesetzt).
2. LibreOffice: in der Seitenleiste erledigt (25.11.2026); als Nächstes ein Overlay auf der Arbeitsfläche (Einrasten
   beim Ziehen, „+“, Strg+Leertaste, Kreismenü).
3. COM, fachliche Lücken: aus der Liste keine mehr offen (erledigt 25.11.2026: Kurvenscheibe als Einzelteil mit
   aufliegenden Stößeln – Drehen der Scheibe bewegt den Stößel-Gleitstein und seine Kette –, Kurvengetriebe zerfallen in
   Drehpunkt, Scheibe und Stößel; Ravigneaux-Sätze (Planetenpaare auf einem Steg mit Bolzenpaaren, Zerlegen, Willis-Übersetzungen);
   Gelenkgrenzen als Anschläge an Gestelldrehpunkten; Kegelradpaare in den
   Drehzahlen des Getriebezugs nach Zähnezahl (sie haben nur Seitenansichten und drehen sich daher nicht sichtbar); das
   zerlegte Differential arbeitet als solches (Räder lose im Korb, Willis mit dem Korb: geradeaus drehen beide Seiten mit
   dem Korb, eine Seite festgehalten → die andere dreht doppelt so schnell); der Ansichts-Alias `elevation`/`section` für
   Wände mit Haustechnik).
4. P2-Module: Verfahrens- und Wärmetechnik (35 Typen), Energiesysteme (30), Robotik (25) erledigt 25.11.2026 (Engine,
   alle Hosts über den Katalog; Moduldoku docs/de/modules/process.md, energy.md, robotics.md); folienweiter Stil:
   ISO-128-Liniengruppen und Schwarz-Weiß als Folienstil für alle Elemente, auch neue (erledigt 25.11.2026 in COM und
   Web); offen: Farbakzente je Modul.
5. P3: Varianten und Zustände, automatisches Diagramm-Layout, Abbildungs-Ablauf, Import (SVG/DXF, GeoJSON/GPX,
   CSV).

### Review am Ende des 25.11.2026 und nächste Schritte

**Heute erledigt:** UI/UX-Runde in LibreOffice (Seitenleiste: Engine-Suche, kontextbezogenes Auswahl-Panel, Operationen
für Mehrfachauswahl, Seitensitzung mit einem Rückgängig-Schritt); die COM-Liste aus Punkt 3 (Kurvenscheibe als Teil und
zerlegbare Kurvengetriebe, Ravigneaux-Sätze, Gelenkgrenzen, Kegelradpaare und Differential in den Drehzahlen des
Getriebezugs, Wände wechseln mit der Haustechnik die Ansicht); drei P2-Module, parallel von Agenten mit
Dateizuständigkeit gebaut – Verfahrens- und Wärmetechnik (35 Typen), Energiesysteme (30), Robotik (25) –, in der Engine
registriert und in PowerPoint geprüft (Szenario `p2-modules`); ISO-128-Liniengruppen als Folienstil in COM und Web
(Szenario `line-group`).

**Durch Prüfung gefunden (und behoben):** Die Bibliothekssuche ließ einen Namensanfang („Lagertank“) vor zur Auswahl
passende Teile rutschen – passende Teile stehen jetzt immer vorn; der Differentialkorb sperrte in den Drehzahlen seine
Räder – er wirkt jetzt als Steg; die nativen Zeichenpläne renderten selbst und übergingen die Liniengruppe –
`Registry.RenderLocal` ist jetzt der einzige Render-Weg; Einlinien-Symbole der Energie saßen außermittig, Kabel knickten
nach einem Ansichtswechsel; PowerPoint-Szenarien lasen die Leiste aus nachhinkenden Log-Kopien – das Add-in meldet seine
Leisten-IDs jetzt direkt.

**Plan-Review – was sich am Plan ändert:**
- *Zwei Render-Wege sind eine Falle.* Jede Funktion, die das Aussehen ändert, bekommt einen Zeichenplan-Test (der Weg,
  den COM und Web für native Formen nehmen), nicht nur einen SVG-/`Registry.Render`-Test.
- *Parallele Modul-Agenten funktionieren*, wenn der Koordinator Solution, Engine-Katalog und Review behält: Jede Galerie
  wird vor dem Merge angesehen (so wurden die Kabelknicke gefunden), und jedes neue Modul bekommt ein
  PowerPoint-Einfügeszenario.
- *Konsistenz über Module ist der nächste Qualitätsschritt:* Leitungen von Fluidtechnik, Haustechnik, Verfahrenstechnik
  und Energie springen noch nicht übereinander; Roboterwerkzeuge docken ohne Flanschausrichtung an; Farbakzente je Modul
  sind offen.

**Als Nächstes, in dieser Reihenfolge:**
1. Web: Prüfung in PowerPoint im Web – braucht das Entwicklerzertifikat des Maintainers (`npm run certs` in
   `hosts/office-web`) oder ein hochgeladenes Webspace-Paket.
2. Konsistenz über Module: eine Kreuzungs-/Sprungregel für alle Leitungsfamilien und Anschlüsse mit Richtung
   (Roboterflansch → Werkzeug, mit „+“ gedreht gesetzt) erledigt 25.11.2026 (dazu: der Render-Kontext trägt die
   Registry, das beendete reihenfolgeabhängige Tests); Werkzeuge folgen Gelenkänderungen und übernehmen die Flanschgröße; eine Akzentfarbe für alle
   Module als Teil des Folienstils (alles erledigt 25.11.2026).
3. LibreOffice: Bedienung auf der Folie erledigt 25.11.2026, soweit UNO es erlaubt – Einrasten nach dem Ziehen
   (Engine `snapMove`, ein Rückgängig-Schritt), Strg+Leertaste ins Suchfeld der Bibliothek, ein Kontextmenü mit den
   Aktionen der Auswahl; in einem echten LibreOffice mit echter Maus- und Tastatureingabe geprüft (`ui_smoke.py` 19,
   `integration_test.py` 70 Prüfungen). Ohne Zeichnen in die Ansicht nicht möglich: Hilfslinien und Beschriftung beim
   Ziehen, Live-Vorschau der Kopplung, „+“-Griffe, Kreismenü.
4. P3: automatisches Diagramm-Layout erledigt 25.11.2026 (Ebenen-Layout, Mehrfachauswahl, alle Hosts über die Engine;
   COM in PowerPoint geprüft); Import von CSV (Diagrammdaten) und GeoJSON/GPX (Kartenrouten und Marker) erledigt 25.11.2026 (COM Menü Extras,
   Web-Import-Knopf; in PowerPoint geprüft); Kompatibilitätsprüfung aller Folien mit Sprung zum Befund (COM; Engine `preflight` für Web und LibreOffice) erledigt
   25.11.2026; Varianten und Zustände als Folienvergleich (neu/geändert/entfernt markiert; COM Menü Extras, Engine
   `diff`) erledigt 25.11.2026; Kompatibilitätsprüfung im Web (Panel für die Seite) und in LibreOffice (Dialog über alle
   Seiten mit Sprung zum Befund) erledigt 25.11.2026; Folienvergleich in LibreOffice erledigt 25.11.2026; offen:
   Folienvergleich und Prüfung über alle Folien im Web-Add-in (beide brauchen die Einheiten der anderen Folien über
   Office.js; Engine `diff` steht bereit), SVG/DXF-Import (Vektorzeichnungen als bearbeitbare Formen – ein eigener
   größerer Baustein).

### Review am Ende der P3-Runde (25.11.2026) und nächste Schritte

**In dieser Runde erledigt:** Varianten als Folienvergleich (Core `Variants`, Engine `diff`; COM Menü Extras, Szenario
`variants`; LibreOffice-Menü, Integrationsprüfung), die Kompatibilitätsprüfung in allen drei Hosts (COM-Fenster über
alle Folien, Web-Panel für die Seite, LibreOffice-Dialog über alle Seiten mit Tastaturnavigation, mit echter Eingabe in
`ui_smoke.py` geprüft), automatisches Diagramm-Layout, Import von CSV/GeoJSON/GPX. Teststand am Ende: .NET 1.698 (18
Testprojekte), Web 207, LibreOffice-Unit 110, LibreOffice-Integration 77, LibreOffice-UI-Smoke 23,
PowerPoint-Szenarien einzeln grün.

**Durch Prüfung gefunden (und behoben):** Ein neuer LibreOffice-Befehl wird stillschweigend ignoriert, wenn er nicht in
der Befehlsliste des Protokoll-Handlers steht; LibreOffice benennt duplizierte Formen um, deren Name auf Ziffern endet,
wodurch in .pptx die Einheiten-ID aus dem Namen abgeschnitten worden wäre – die Namen werden jetzt aus den Attributen
wiederhergestellt; die Foto-Regel nannte nur das DPMA, obwohl sie für alle Ämter gilt; der erste Kompatibilitätsbefund
einer Seite hat kein Element, die Navigation muss also seitenweite Befunde behandeln.

**Plan-Review – was sich am Plan ändert:**
- *Gleicher Befehl, gleicher Name, gleicher Ort in jedem Host.* „Kompatibilität (Zeichnungsregeln)“ und „Mit vorheriger
  Folie vergleichen (Varianten)“ heißen in COM und LibreOffice jetzt gleich. In COM stehen beide im Menü Extras; mit
  Stückliste und Datenexport bilden sie eine Familie „Prüfen“ – eine Menüband-Gruppe *Prüfen* (Kompatibilität,
  Vergleichen, Stückliste, Daten exportieren) machte sie ohne Menü auffindbar. Zur Entscheidung durch den Maintainer
  vorgeschlagen, nicht gebaut.
- *Jeder Host-Befehl bekommt einen Weg ohne und einen mit sichtbarem Fenster.* Der LibreOffice-Dialog protokolliert
  sein Ergebnis, wenn kein Fenster sichtbar ist; das hat den Integrationstest möglich gemacht, `ui_smoke.py` prüft den
  echten Dialog.
- *Funktionen, die andere Folien brauchen (Web),* warten auf die Office.js-Prüfung in PowerPoint; sie blind zu bauen,
  verstieße gegen die Regel „keine Scheinfunktionen“.

**Als Nächstes, in dieser Reihenfolge:**
1. Web in PowerPoint (wartet auf den Maintainer: Entwicklungszertifikat über `npm run certs` in `hosts/office-web`
   oder ein hochgeladenes Webspace-Paket). Web-Prüfung über alle Folien, Folienvergleich und Eckenradius sind gebaut
   (25.11.2026, mit nachgebautem Office.js unit-getestet) und warten auf diesen Lauf.
2. SVG/DXF-Import – erledigt 25.11.2026 (Core `VectorImport`, Engine `importVector`; COM Prüfen ▸ Importieren,
   Web-Importknopf, LibreOffice-Menü; Szenario `vector-import`, LibreOffice-Integrationsprüfung).
3. Menüband-Gruppe *Prüfen* in COM – erledigt 25.11.2026 (Kompatibilität, Vergleichen, Importieren, Daten exportieren).
4. Offene Details: Schnittlinie je Wand; Grenzen der Bedienung auf der Folie in LibreOffice (Hilfslinien beim Ziehen
   brauchen Zeichnen in die Ansicht); echte Läufe auf Webspace und mit dem Installer; der Eckenradius im Web-Host
   (PowerPointApi-1.10-Anpassungen) ist gebaut, aber in PowerPoint noch nicht ausgeführt. Kurven und
   Kreuzungen behalten seit 25.11.2026 bei jeder Fahrstreifenzahl die Fahrstreifenbreite (sie wachsen mit).

**Test des Maintainers 25.11.2026 – gefunden und behoben:** Das Einfügefeld scheiterte beim zweiten Öffnen (es gab
gemeinsam genutzte Vorschaubilder frei); „+“ an skalierten Elementen setzte Teile in Bibliotheksgröße an (jetzt wird der
Maßstab weitergegeben, geprüft für jedes Element: 861 Anbau-Platzierungen und 169 Quick-Adds, `BuildAllElementsTests`);
eine Straße wurde am „+“ von Fahrstreifen 2 mit Fahrstreifen 1 fortgesetzt, und Kurven, Kreisring und Kreuzungsarme boten
„+“ an Sehnenstößen und inneren Enden an; Straßengrößen passten nicht auf eine Folie (eine Kreuzung war 160 mm) und die
Zufahrten des Kreisverkehrs waren schmaler als die Straßen – Draufsichten teilen jetzt den Faktor 0,6 und eine
Fahrstreifenbreite; abgerundete Rechtecke in COM ignorierten ihren Radius.

**Bibliotheks-Review (25.11.2026, Wunsch des Maintainers):** jedes Element jedes Moduls per Test geprüft
(`LibraryAuditTests`: Einfügen, Zeichnen innerhalb der Box, jeder Parameterwert, jede Ansicht, jede Kontextaktion,
Skalieren, Engine-Rundlauf mit Rückgängig/Wiederherstellen – 1.273 Elemente, 21.341 Prüfungen, 0 Fehler;
`CouplingAuditTests`: eine an jedem der 2.193 Ports angedockte Linie folgt Verschieben, Drehen und Skalieren;
`BuildAllElementsTests`: „+“ an skalierten Elementen). Überschneidungen bereinigt: `LibraryItem.Alternative` hält eine
Doppelung aus der Bibliothek, solange ihre bessere Alternative registriert ist (Module bleiben allein nutzbar, bestehende
Folien werden weiter gezeichnet); Namen, die Verschiedenes meinten, wurden eindeutig; ein Test verhindert, dass zwei Module
wieder denselben Namen anbieten. Aus dem Review noch offen: die Reihenfolge der Elemente innerhalb jedes Moduls
(Häufiges zuerst), Kopplung über Modulgrenzen über das allgemeine Andocken an Ports hinaus, ein Tabellen-Dateneditor für
Diagramme in COM.

### Diagramme v2 – matplotlib, aber interaktiv (Wunsch des Maintainers 25.11.2026)

Plan: [docs/de/design/charts-v2.md](design/charts-v2.md) – jedes Teil eines Diagramms auswählen, umschalten und
formatieren (auch mit PowerPoints eigenen Werkzeugen), gestapelte Panels mit gemeinsamer Achse und Phasenlinien,
Wertlinien, schattierte und schraffierte Bereiche, Maßpfeile und Bezugszeichen für technische Abbildungen, Kurven aus
Funktionen und Handskizzen, Achsenbrüche, matplotlib-Export, Diagramme aus Bildern. Koordinatensysteme und
Funktionsgraphen des Mathe-Moduls ziehen ins Diagramm-Modul; Geometrie und Vektoren bleiben in `math`.

1. **Teile (erledigt 25.11.2026 für Engine und COM):** `SketchObject.Parts` (Aussehen je Teilschlüssel: Stil oder
   ausgeblendet, Art-Schlüssel gelten für alle), `ObjectType.Parts`/`PartActions`, `Registry.Parts`/`PartAt`/
   `PartActions`, im einzigen Renderpfad angewandt; Diagramme versehen jedes Stück mit Schlüssel (`series.0`,
   `marker.0`, `bar.0`, `axis.x`, `label.y`, `grid.major` …); Engine `parts`, `partAt`, `partActions`,
   `applyPartAction`, `setPartLook`; COM: Einzelformen tragen `ISK_PART`, native Formatierung einzelner Teile geht in
   genau diese Teile, ein Klick ins ausgewählte Diagramm wählt das Teil (Leiste, Kreismenü, Liste „Teile …“, Umriss).
   Offen: Teilauswahl in Web und LibreOffice; Tab-Durchlauf durch die Teile.
2. **Abbildungsmodell (erledigt 25.11.2026):** `chart.figure` mit versionierter JSON-Spezifikation – gestapelte Panels,
   Prinzip- und Datenachsen, Markierungen über alle Panels, Wertlinien, Bereiche (auch „nur wo A über B“) mit Schraffur,
   Anmerkungen, Maßpfeile, Bezugszeichen, Bildunterschrift; die drei Figuren des Maintainers als Vorlagen;
   Tabelleneditor für Diagrammdaten in COM (Raster, leere Zeile = neue Reihe, Einfügen aus Excel).
3. **Kurven aus Funktionen und Skizzen (erledigt 25.11.2026):** 13 Funktionsgeneratoren mit Textform, Skizzenerkennung
   (10 Arten, sonst Glättung), COM „Kurve skizzieren“ in XY-Diagrammen und Abbildungen (mit echter Maus geprüft).
   Achsenbrüche zeichnen XY-Diagramme und Abbildungen seit 25.11.2026 (Zickzack oder Schrägstriche, Aktionen an den
   Achsteilen); nicht nach matplotlib/pgfplots exportiert (nur Kommentar).
4. **matplotlib- und pgfplots-Export (erledigt 25.11.2026):** `chart.matplotlib` (.py) und `chart.pgfplots` (.tex) für
   alle Diagrammtypen samt Abbildungen, Teil-Aussehen berücksichtigt, Texte bearbeitbar; Python-Syntax geprüft, aber noch
   nicht mit matplotlib ausgeführt oder mit LaTeX übersetzt (hier nicht installiert). Zusammenlegung mit Mathe erledigt 25.11.2026:
   `chart.math.axes` und `chart.math.function` (Formelauswertung, Funktionsfamilien, Generatoren); die Mathe-Einträge
   treten zurück.
4a. **Bearbeitbare Exporte (Maintainer 25.11.2026):** LaTeX – jede Zeichnung (Flussdiagramme, Blockschaltbilder,
   Skizzen) als TikZ mit Texten als TikZ-Knoten (Dokumentschrift, Formatierung und Formeln bleiben in LaTeX
   bearbeitbar, Umlaute und Sonderzeichen maskiert), Diagramme und Abbildungen als pgfplots (Achsen, Teilung, Legende,
   Beschriftungen, Wertlinien, schraffierte Bereiche als LaTeX-Code, Daten eingebettet), eigenständig oder als
   `tikzpicture` zum `\input`; SVG – Texte bleiben `<text>` (schon so), jedes Element und Teil wird eine benannte Gruppe
   (`id`/`class` mit Teilschlüssel, Inkscape-Ebenennamen), Schraffuren als Muster, damit Text und Stile in
   Inkscape/Illustrator bearbeitbar sind. Beides über die Exporter der Engine, in allen drei Hosts angeboten.
   Erledigt 25.11.2026: TikZ für jede Zeichnung (`latex.tikz`, Core `TikzExporter`), bearbeitbares SVG (Engine
   `renderPageSvg` Modus `export`, SVG-Export im Web). Offen: pgfplots für Diagramme (nach dem Abbildungsmodell),
   SVG-Exportmodus in COM/LibreOffice.
4b. **Import von matplotlib und LaTeX (Maintainer 25.11.2026, geplant):** die Umkehrung der Exporte – ein
   matplotlib-Skript (.py) oder eine LaTeX-Datei (pgfplots `axis`/`groupplot`, TikZ `tikzpicture`) wird zu bearbeitbaren
   Elementen: pgfplots- und matplotlib-Diagramme werden Diagramme oder Abbildungen (Reihen aus `plot`/`scatter`/`step`/
   `bar`/`barh`/`fill_between`/`axhline`/`axvline`/`annotate`, `\addplot coordinates/table`, `fill between`,
   Achsbeschriftungen, Bereiche, Log-Modi, Legenden, Subplots/Groupplots als gestapelte Panels), TikZ-Zeichnungen werden
   Grundformen, Pfeile und Texte (`\draw`, `\node`, `\fill`, Farben, Strichmuster, Pfeilspitzen). Code wird gelesen,
   nie ausgeführt: ein sicherer Parser für den literalen Teil (Listen, Zahlen, Schlüsselwortargumente, einfache
   `numpy.linspace`/`arange` und Arithmetik darauf); weiter Berechnetes wird als nicht importiert gemeldet. Dateien aus
   unseren eigenen Exportern kommen exakt zurück (Tests). Über den Importbefehl in jedem Host (COM Prüfen ▸ Importieren,
   Import-Knopf im Web, Import in LibreOffice) und durch Einfügen von Code aus der Zwischenablage.
5. **Diagramme aus Bildern (erledigt 25.11.2026 für COM):** Übernahme des Slidemax-Scanners (Balken/Säulen,
   Ziffernbeschriftung), neuer Kurven-Digitalisierer, `ChartFromPicture`; COM Prüfen ▸ „Diagramm aus Bild …“
   (Zwischenablage oder Datei), in PowerPoint geprüft. Offen: Engine-Methode und Befehle in Web/LibreOffice.

**Flussdiagramme (Beispiel des Maintainers 25.11.2026, erledigt):** Flussdiagrammsymbole passen ihren Text ein und
umbrechen ihn, Startkreis und Ende als Doppelkreis, Winkelverbinder führen nach ihren angedockten Seiten (C-Läufe mit
Abstand für „ja“-Ausgänge und Rücksprünge) und tragen eine Beschriftung „ja“/„nein“, das Diagramm-Layout dockt Zweige
und Rücksprünge seitlich an und berechnet den Abstand, gestrichelte Notizrahmen. Offen: hindernisbewusste Führung bei von
Hand gesetzten Kästen.

### Fit-Gap technische Abbildungen (Recherche 25.11.2026)

Recherche der Praxis von EPA/USPTO/PCT/DPMA und von Abbildungen aus echten Anmeldungen gegen die Bibliothek. In Arbeit
(Agenten mit Dateizuständigkeit): Beschriftung – optionale Schritte, Symbole nach ISO 5807 (vordefinierter Prozess,
Seitenverbinder, Schleifenbegrenzung, Vorbereitung, manuelle Bearbeitung, Datenbank, Verzögerung), Verzweigung/
Zusammenführung, Ja/Nein-Ausgänge beim Schnelleinfügen, Leitungssprünge und Abzweigpunkte an Verbindern, Blockpfeile,
Doppellinienpfeile, Pfeilpaare, Bus-Schrägstrich mit Anzahl, Tabellen, Ansichtspfeile, Einzelheiten, Werkstoff-
schraffuren, Wärmeflusspfeile; Diagramme – Regelkreisblöcke (Summierstelle, Multiplikationsstelle, Übertragungsglied),
Rechnersystem-Vorlagen und Bus, Kommunikationssymbole (Telefon, Basisstation, Router, Satellit, IoT, Funkstrecke),
Paket-/Rahmen-/Speicherlayouts, Sequenzfragmente und Nachrichtennummerierung, Oberflächen-Wireframes, Zustandskreise.
Später: digitale Zeitdiagramme (`chart.timing`, mit Diagramme v2), isometrische Teile (`mech.iso.*`), „bewegte Lage“
als Phantomkopie, Batteriezellen-Anordnungen und Kühlplatten, Optik-Modul, Polar-/Hysterese-/Konstellations-/Augen-/
Sankey-Diagramme.

### Review am Ende des 25.11.2026 (Diagramme v2, Abbildungen, Anschlüsse) und nächste Schritte

**Heute erledigt:** Teile von Elementen in allen drei Hosts; das Abbildungsmodell mit den Figuren des Maintainers;
Kurven aus Funktionen und Skizzen; Diagramme aus Bildern; TikZ- und bearbeitbarer SVG-Export; Flussdiagramme wie von
Hand gezeichnet (seitenbewusste Verbinder, Layout ohne Linien durch Kästen); das Fit-Gap für Abbildungen
(Flussdiagrammsymbole, Block-/Doppel-/Paarpfeile, Abzweigpunkte und Sprünge, Tabellen, Regelkreise,
Kommunikationssymbole, Datenlayouts, Sequenzfragmente, GUI-Wireframes, interaktive Pools und Bahnen); Anschluss-„+“ für
jedes Modul mit Anschlüssen (PV, TGA, Elektro, Fluid, Prozess, Maschinen; in COM geprüft); Überarbeitung des COM-Menübands
(Extras mit Logo, Module/Linienstärken/Akzentfarbe darin, Prüfen mit Kompatibilität und Diagramm aus Bild, untere Zeile
im Layout, scharfe Symbole, Schwarz-Weiß als Umschalter je Folie); Export von Auswahl oder Folie; Dialoge über dem
ausgewählten Element behoben; das Wort „Patent“ aus allen Texten entfernt.

**PowerPoint-Szenarien grün:** chart-parts, chart-sketch, chart-picture, chart-data-editor, connect-plus,
dialog-over-unit, diagram-layout, compatibility-check, ribbon-look.

**Plan-Review – als Nächstes, in dieser Reihenfolge (erst COM, dann Web, dann LibreOffice):**
1. Gleichstand der Hosts für die heutigen Engine-Funktionen: Anschluss-„+“ (Web: Tooltips und `medium`, LibreOffice:
   Portbezeichnungen), Diagramm aus Bild und Skizzieren (Engine-Methoden `chartFromPicture`/`sketchCurve`, Spur im Web,
   Dialog in LibreOffice), Export von Auswahl/Folie in Web und LibreOffice, Abbildungsvorlagen in beiden Hosts prüfen.
2. Achsenbrüche in XY-Diagrammen und Abbildungen zeichnen; Zusammenlegung mit Mathe (Koordinatensysteme und
   Funktionsgraphen als Diagrammvorlagen, Einträge des Mathe-Moduls treten über `LibraryItem.Alternative` zurück).
3. Folien bereinigen zur Weitergabe (unten; Engine und PowerPoint-COM fertig 25.11.2026, Web und LibreOffice offen).
4. Hindernisbewusste Führung bei von Hand gesetzten Flussdiagrammkästen; Tab-Durchlauf durch Diagrammteile;
   isometrische Teile, bewegte Lagen, Batteriezellen-Anordnungen, Optik-Modul (Fit-Gap „später“).
5. Kennfeld-Meldung (wartet auf erneuten Versuch des Maintainers), Web-Prüfung in PowerPoint (braucht das
   Entwicklerzertifikat).

**Heute bestätigte UI/UX-Regeln:** ein Platz je Befehlsfamilie in jedem Host (Prüfen: Kompatibilität, Vergleichen,
Diagramm aus Bild, Import, Export); Umschalter zeigen den Zustand der aktuellen Folie (Schwarz-Weiß, Linienstärken,
Akzent), Arbeitsmodi sind Nutzereinstellungen (Einrasten, Leiste, Verankern, Bewegen); jeder modale Dialog bekommt Maus
und Tastatur (kein Hook darf Eingaben eines Dialogs im Vordergrund schlucken); Unterauswahl folgt einem Muster (Klick
ins ausgewählte Element wählt das Teil; Leiste und Kreismenü wirken darauf; „Ganzes Element“ verlässt es); jedes „+“
sagt, was es anfügt.

### Folien bereinigen zur Weitergabe (Maintainer 25.11.2026; Engine und COM fertig 25.11.2026, Web und LibreOffice offen; wie Slidemax)

Ein Befehl „Folien bereinigen“ für Auswahl, Folie oder ganze Präsentation, bevor Folien das Unternehmen verlassen:
Diagramme und Abbildungen entweder **normiert** (gleiche Verhältnisse und Formen, Werte und Achszahlen unkenntlich –
z. B. auf 0…1 oder Indexwerte skaliert, Skalenbeschriftungen ersetzt) oder **randomisiert** (plausible Zufallswerte mit
gleichem Aussehen, Kurven behalten ihren Charakter); wahlweise Texte, Bezugszeichen, Namen, Notizen, Kommentare,
ausgeblendete Folien und Dokumenteigenschaften entfernen oder ersetzen. Ein Rückgängig-Schritt und ein Bericht, was
geändert wurde; zuerst COM (Extras oder Gruppe Prüfen), dann Web und LibreOffice über denselben Engine-Befehl.

**Engine fertig (25.11.2026, docs/de/user-guide/README.md Abschnitt 6d):** `ObjectType.Sanitize` mit `SanitizeOptions`
(Modus keiner/normiert/randomisiert, Kategorien umbenennen, Texte ersetzen, Metadaten entfernen, Startwert, Streuung),
`Sanitizer.Apply` mit zweisprachigem `SanitizeReport`, Engine-Methode `sanitize` (IDs oder Seite, ein Rückgängig-Schritt,
Zustand + Bericht). Alle Diagrammtypen sind abgedeckt (XY, Balken, Achsen, Drehmoment, Wirkungsgrad, Pumpe/Ventilator,
Bode, Toleranzband, Abbildung); außerdem Längen- und Radiusmaße, Tabellen und Bauteilwerte elektrischer Schaltzeichen.
Offen: die Host-Befehle (zuerst COM-Dialog: Umfang Auswahl/Folie/Präsentation, Modus, die vier Optionen, Startwert im
Bericht; dann Web und LibreOffice); Inhalte der Präsentation außerhalb des Engine-Modells (native PowerPoint-Diagramme und
-Tabellen, Notizen, Kommentare, ausgeblendete Folien, Dokumenteigenschaften); Werte weiterer Module (Stücklisten leiten
sich von den Teilen ab und folgen ihnen; Kennwerte von Energie und Gebäudetechnik, Maße in Karten und Architektur,
mechanische Parameter als Beschriftung); Winkelmaße behalten ihren Wert (der Winkel ist in der Zeichnung sichtbar).

### Rückmeldungen des Maintainers 25.11.2026 (abends), COM zuerst

- Ribbon (erledigt 25.11.2026): PowerPoints Tabellen-Dropdown unter den Formen in den Grundlagen; Schwarz-Weiß direkt vor
  Extras; Bemaßung im Linien-Katalog; Katalogsymbole: schraffiertes Quadrat für Formen und Schraffur, die Verzweigung für
  Ablaufdiagramme, der Lagerbock für Gelenke und Lagerungen; Umschalter „Großbuchstaben“ rechts neben Hochgestellt
  (nativer Text über PowerPoint, InventaSketch-Elemente über den Stil `Caps`, der Modelltext behält seine Schreibweise);
  untere Zeile der Gruppe Layout: Auswahlbereich, Bild einfügen, Zuschneiden; die drei Beispielabbildungen des
  Maintainers sind aus der Bibliothek (stattdessen eine neutrale Prinzipabbildung; die Beispiele bleiben über ihre Id
  erreichbar).
- **Vollständiges UI/UX-Review der Interaktion mit allen Elementen (Maintainer 25.11.2026, höchste Priorität):** ein
  durchgängiges Konzept, was man wo findet und wie man es bedient – direktes Bearbeiten (Punkte, Enden, Grenz- und
  Wertlinien in Diagrammen ziehen, skalieren, drehen), Einrasten, neu Einrasten und Lösen, Verbinden und Weiterbauen,
  passende Elemente einfügen, Ansichtswechsel, Dateneingabe; was an das Element (Griffe), in die Kontextleiste (wenige
  klare Piktogramme), ins Kreismenü (vollständig, beschriftet, feste Sektoren), ins Ribbon und in die Seitenleiste gehört;
  eine Bildsprache für Griffe und Zustände (verankert, abhängig, eingerastet); Rückmeldung, was sich mitbewegt; große
  Trefferflächen, wenig Text, verständlich für neue und ältere Anwender. Konzept: docs/de/design/interaction-ux.md (in
  Arbeit), dann COM, Web, LibreOffice.
- Überprüfung von Kontextleiste, Kreismenü und Griffen („wichtiger Punkt“): Griffe dürfen sich nie überlagern (kurze
  Rohre und Kabel), ein „+“ je Bedeutung, jeder Eintrag in Leiste und Kreismenü erklärt sich selbst, Suchfenster schließen
  bei Klick außerhalb, Tabellen bekommen „+“ an jeder Seite für Zeilen und Spalten. In Arbeit (Entwurfsnotiz
  docs/de/design/overlay-ux.md).
- Skizzierte Kurven: umschaltbar zwischen geglättet, interpoliert, angenäherter Funktion, geraden Segmenten und wie
  gezeichnet; sauberer Standard (entrauschte Spur). In Arbeit.
- Diagramme: Grenzwertlinien, Wertlinien und Markierungen interaktiv ziehen (Ziehgriffe in Core, Engine
  `dragHandles`/`moveHandle`, COM-Overlay). In Arbeit.
- Später: Die Vorschau im Seitenleisten-Editor ist nicht live, während sich die Folie ändert, und die Seitenleiste zeigte
  im Build des Maintainers noch die alte Bezeichnung für die Kompatibilitätsprüfung (die Web-Texte sind seit 25.11.2026
  sauber; nach dem nächsten Web-Build in der COM-Seitenleiste prüfen).

### Plan-Review, Ende 25.11.2026 (Nacht)

**Erledigt seit dem Review am Abend (in main):**
- Bedienkonzept für alle Elemente (docs/de/design/interaction-ux.md) und seine erste COM-Umsetzung: ein Griff-Layout
  ohne Überlagerung (PowerPoints eigene Griffe zählen als Hindernis, 24 px Trefferfläche), ein „+“ je Bedeutung
  (Weiterbauen und Verbinden bei Kabeln und Rohren zusammengelegt, Ecken als Punkte), Leistengruppen mit Trennern und
  ein „⋯“, das das Kreismenü öffnet, ein Kreismenü mit acht festen beschrifteten Plätzen (Text, Bearbeiten, Einfügen,
  Duplizieren, Stil, Löschen, Ansicht, Anordnen) und einzeiligen Hinweisen, das Einfügefeld schließt bei Klick
  außerhalb, Tabellen bekommen Zeilen und Spalten an jeder Seite, Ziehgriffe in Diagrammen.
- Diagramme: skizzierte Kurven wechseln zwischen geglättet, interpoliert, Ausgleichsfunktion, geraden Abschnitten und
  wie gezeichnet, ohne die Zeichnung zu verlieren; Grenzlinien, Wertlinien, Markierungen, Achsmarken und
  Bereichsränder werden mit Griffen gezogen (Core `DragHandles`, Engine `dragHandles`/`moveHandle`); digitale
  Zeitdiagramme `chart.timing` (4 Vorlagen).
- Import von matplotlib-, pgfplots- und TikZ-Code (gelesen, nie ausgeführt; Engine `importCode`; COM Prüfen ▸
  Importieren mit Dateien und Zwischenablage; Bericht über Nicht-Importiertes).
- Optik-Modul (22 Typen, 35 Einträge, Strahlen live durch Linsen, Spiegel, Prismen, Strahlteiler, Gitter verfolgt).
- Web und LibreOffice: Folien bereinigen, Export von Auswahl oder Folie; LibreOffice Diagramm aus Bild.

**Als Nächstes, in dieser Reihenfolge (COM zuerst):**
1. Erledigt 26.11.2026 (Engine für Beschriftung, Robotik, Kinematik, Geometrie, Karten, Optik, Diagramme; COM): Bedienkonzept Phase 1 (Konzept Abschnitt 9): Griffe für alle Typen mit Werten (Maße, Winkel, Gelenke,
   Achsabstände), Abhängigkeiten beim Überfahren hervorheben, ein Piktogramm eine Bedeutung (Engine-Test), Aktionen
   entfernen, die eine Auswahl oder Ansicht doppeln, „+“ zwischen Tabellenzeilen/-spalten, Eckpunkt dort einfügen, wo
   er gezeichnet ist; COM-Ribbonsymbole überall im selben Linienstil (Menüs der Gruppe Elemente).
2. Erledigt 25.11.2026: COM: „Strahlenbündel einfügen“ (Optik) muss den neuen Strahl einfügen (Aktionsergebnisse mit neuen Objekten werden
   Einheiten).
3. Erledigt 25.11.2026: Host-Doku (powerpoint-com.md EN/DE) auf die neue Leiste, das Kreismenü und die Griffe umschreiben.
4. Erledigt 26.11.2026 (Web: zwei Runden, mit Unit-Tests, Prüfung im Browser offen; LibreOffice: Klapplisten, acht Kontextplätze, Werte-Panel, Rechner, Code-Import, Verbundene auswählen, Schein, Einfügestellen): Phase 2: dasselbe Konzept im Web-Add-in (`HandleLayout` portieren, Leistengruppen, Kreismenü-Plätze),
   Code-Import-Knöpfe in Web und LibreOffice, Diagramm-Ziehgriffe im Web.
5. Erledigt 26.11.2026 (COM): Phase 3: Hinweise bei der ersten Benutzung, größere Oberfläche für Sehschwache (Mehr ▸ „Größere Bedienelemente (125 %)“).
6. Erledigt 26.11.2026 (Engine: Griffe für Brennpunkte, Bündel, Strahlrichtung; Bildkonstruktion; COM: Abhängiges folgt beim Ziehen live): Optik (Idee des Maintainers 25.11.2026, optional): interaktive Lichtstrahlen – Quelle, Linse oder Spiegel ziehen
   und die Strahlen folgen live beim Ziehen; Startwinkel des Strahls oder Brennpunkt mit Griffen ziehen; Bildpunkt
   anzeigen.
7. Ribbon (erledigt 25.11.2026): die Gruppe Prüfen ist in das Menü „Mehr“ gewandert (vorher „Extras“, Abschnitt
   „Prüfen und Austausch“); gezeichnete 16-px-Symbole für die Grundlagen-Kataloge und die zusammengeklappten Gruppen
   Elemente und Text; das Tabellen-Dropdown als eigenes Menü in gleicher Breite; Fluidtechnik teilt sich ein Menü mit
   der Verfahrens- und Wärmetechnik (zwei Abschnitte mit Titel; die Module bleiben getrennt, weil ISO 1219 und ISO 10628
   Pumpen, Ventile und Leitungen unterschiedlich zeichnen); Katalogvorschauen füllen Ellipsen und abgerundete Rechtecke
   als solche (keine weißen Quadrate), winzige Elemente bleiben klein.
8. Auswahl (Maintainer 25.11.2026, in Arbeit): eine klare Auswahldarstellung für Einzel-, Mehrfach- und verbundene
   Auswahl (weicher blauer Schein um die genaue Kontur, wie der Verlauf bei Slidemax), damit bei übereinanderliegenden
   Elementen klar ist, was ausgewählt ist; „Verbundene auswählen“: Elektro- und Fluidnetze, Schleifen, was sich mitbewegt
   (Wellen, Zahnräder, Riemen), alle folgenden Elemente (Ablaufdiagramme, Ketten), geschlossene Raumwände. Angefügte
   Elemente erscheinen an der geklickten Seite (Einpassen mit Vorzugsrichtung).
9. UI/UX-Review aller Elemente, Kombinationen und Abläufe (25.11.2026, docs/de/design/ux-review-2026-11-25.md): lesbare
   Leiste und lesbares Kreismenü, Elementname am Bearbeiten-Platz, schrittweises Einblenden, Leiste mit vier Knöpfen;
   Folgepunkte F2 folienweite Symbolgröße, F3 Piktogramm- und Beschriftungshygiene, F4 Review der Mehrfachauswahl.
10. **Erledigt 26.11.2026 (COM-Schein je Teil, Web-Schein, LibreOffice-Leuchteffekt): Auswahldarstellung überall (Maintainer 25.11.2026):** der blaue Schein auch für jedes auswählbare Teil: Kurven,
    Flächen, Achsen, Grenzlinien, Pfeile und Beschriftungen von Diagrammen und Abbildungen (COM: das ausgewählte Teil
    leuchtet, der Rest des Elements schwach – umgesetzt, in PowerPoint noch zu prüfen), und dasselbe im Web-Add-in und in
    LibreOffice.
11. **Erledigt 26.11.2026 (Engine + COM: Mehr ▸ „Farbe nach Medium“ mit Farben nach IEC 60445/DIN 2403 und Legende; Oberfläche Web/LO offen): Verbundene Elemente, erweitert (Maintainer 25.11.2026):** neben Netzen, Schleifen, „bewegt sich mit“, folgenden
    Elementen und Raumwänden: der Kraftfluss durch mechanische Baugruppen; Leitungen bis einschließlich Gerät und
    darüber hinaus weiter; Darstellungsoptionen je Medium, wo sinnvoll – Bus gegen Energie, DC/AC (Farben L1/L2/L3/N/PE),
    warm/kalt (Vorlauf/Rücklauf), Druck/Rücklauf/Leckage, Signal – als folienweiter Farbmodus und als Hervorhebung der
    verbundenen Auswahl.
12. **Erledigt 26.11.2026 (Engine + COM: Bezeichnungen, Endmarkierungen, Fortsetzungsmarken „→ W3, Folie 4“, Verbundene auswählen ▸ Gleicher Name; Oberfläche Web/LO offen): Namen, die zusammengehören, auch folienübergreifend (Maintainer 25.11.2026):** jede Leitung, jedes Kabel, jedes
    Rohr kann eine Bezeichnung tragen (und einen Wert, wo sinnvoll: Querschnitt, Typ, Bemessung, DN, Durchfluss);
    Leitungs- und Kabelenden bekommen Endmarkierungen; gleicher Name heißt gleiche Verbindung – auch über Folien hinweg
    (vier Wände eines Raums auf vier Folien: Wo eine Leitung die Folie verlässt, steht, wo sie weitergeht, „→ W3 Folie
    4“, und Auswahl/Schein zeigen die Fortsetzung). Jedes Element bekommt Bezeichnung und Wertbeschriftung, wo sinnvoll
    (Widerstand, Kondensator, Spule, Sicherung, Motor, Pumpe, Ventil, TGA-Geräte), automatisch platziert und bei
    Änderungen erhalten.
13. **Erledigt 26.11.2026 (Engine; Moduldoku docs/de/modules/switchgear.md): Elektroinstallation und Schaltschrank (Maintainer 25.11.2026):** ein Modul Verteiler/Schaltschrank: Hutschienen,
    Reihenklemmen (Durchgang, PE, N, Sicherung, Mehrstock), FI (RCD), Leitungsschutzschalter, FI/LS, Überspannungsschutz,
    Hauptschalter, Zähler, Schütze, Relais, Bus-Aktoren und -Koppler (KNX u. a.), Netzteile, Schalter und Taster,
    Kabelkanäle – mit Betriebsmittelkennzeichen (Ideen nach IEC 81346) und Bemessungswerten. Exporte: Liste der
    Hausinstallation, Netz-/Stromkreisplan (welcher Stromkreis versorgt welchen Raum/welches Gerät), Verteilerbelegung
    und -beschriftung, Klemmenplan (Klemmleiste mit Adern, Querschnitten, Farben, Zielen), Kabelliste.
14. **Technische Berechnungen, interaktiv (Maintainer 25.11.2026):** überall, wo Werte eingegeben werden können (Elektrik
    und Elektronik, Maschinenelemente, Maschinen, Fluidtechnik, Solar/Energie, TGA, Verfahrenstechnik), werden abgeleitete
    Werte live berechnet und auf Wunsch angezeigt: U/I/P/R, C, L, Impedanz und Zeitkonstanten; Drehzahl, Drehmoment,
    Leistung, Übersetzung, Achsabstand aus Modul und Zähnezahl; Durchfluss, Druck, Kraft; Wärmemenge und Wärmestrom;
    PV-Strangspannungen und Ertrag. Konzept und Katalog: docs/de/design/engineering-calculations.md (erledigt
    25.11.2026: Grundsätze, Formelkatalog mit Quellen je Fachgebiet, ~35 Plausibilitätsprüfungen, verknüpfte
    Diagramme, modulübergreifende Ketten). Stufen, jeweils zuerst COM, dann Web und LibreOffice über die gemeinsame
    Engine-API:
    - **Calc 0** Größen, Einheiten, ein Parser/Formatierer (4k7, µF, min⁻¹, °C gegenüber K, Toleranzen); ein
      Einheitenumrechner und ein Rechner mit Einheiten („230 V * 16 A“, „1500 min⁻¹ in rad/s“; Maintainer 25.11.2026),
      Engine `convert`/`calc`, COM-Fenster im Menü Mehr und in der Wertekarte mit Calc 2.
    - **Calc 1** Beziehungs-Engine und Engine-API (values, setValue, clearValue, explain, dragValue, checks); eingegebene
      Werte werden nie überschrieben, Widersprüche zeigen beide Werte.
    - **Calc 2** COM-Oberfläche: Stufenumschalter (Schnellskizze / Erkunden / Ingenieur), Schaltfläche Werte, Kreismenü
      Bearbeiten ▸ Werte ▸, Wertekarte, Beschriftungen, Griffe/Schieber, Formeln Schritt für Schritt.
    - **Calc 3 (erledigt 26.11.2026)** Elektro und Maschinenelemente (Reihe/parallel, LED, Räderzüge n/M/P, Riemen, Ketten, Gewindetriebe,
      Federn, Lager, Motoren) mit Prüfungen.
    - **Calc 4 (erledigt 26.11.2026)** Fluid, Wärme/Verfahren, Gebäudetechnik, Energie/Solar und modulübergreifende Ketten.
    - **Calc 5 (erledigt 26.11.2026, Engine + COM-Griffe für den Betriebspunkt)** verknüpfte Diagramme (Drehmoment-Drehzahl, Pumpe/Anlage, PV I-U, Bode, Sprungantwort, Getriebeplan,
      Heizkurve).
    - **Calc 6** Ingenieur-Extras (Toleranzintervalle, Rechenblatt, Quellen und Prüfeinstellungen). Eigene Prüfgrenzen und eine Quellenansicht für Beziehungen wurden am 04.12.2026 in allen drei Hosts ergänzt.
    **Leitbild (Maintainer 25.11.2026):** schnell skizzieren, aber auch interaktiv und spielerisch lernen und verstehen,
    und physikalisch korrekt und technisch präzise zeichnen und rechnen, mit Plausibilitätsprüfungen (behutsame Hinweise
    mit Regel und Quelle: Zahnräder mit unterschiedlichem Modul, Sicherung kleiner als die Leitungslast, PV-Strang über
    der Maximalspannung des Wechselrichters bei Kälte …); dasselbe für Diagramme (Kurven aus Elementwerten erzeugt oder
    mit ihnen verknüpft, mit Betriebspunkt, z. B. Motor-Drehmoment/Drehzahl, Pumpen- gegen Anlagenkennlinie,
    PV-Kennlinie mit MPP, Bode-Diagramm eines RC-Glieds); und modulübergreifend, wo sinnvoll (E-Motor → Kupplung →
    Getriebe → Rad, PV → Wechselrichter → Verteiler → Stromkreise, Pumpe → Rohrnetz → Wärmetauscher → Heizkörper).
15. Später: Seitenleisten-Vorschau live, Ablauf-/GRAFCET-Diagramme, isometrische Teile, bewegte Lagen,
   Batteriezellen-Anordnungen, hindernisvermeidendes Routing für von Hand platzierte Ablaufkästen.

### Weitere sinnvolle Module und Funktionen

- **Technische Gebäudeausrüstung (TGA, P1 nach den Diagrammen; erledigt am 24.11.2026, Modul `building-services`,
  docs/de/modules/building-services.md; ganze Installationen wechseln Grundriss ↔ Schnitt ↔ Schema über `AssemblyViews`
  mit der Regel des Moduls; Wände, Türen und Fenster wechseln in ihre Ansicht mit
  (Ansichts-Alias `section`/`elevation`, 25.11.2026); offen: Schnittlinie je Wand; die
  Elektro-Hausinstallationssymbole sind seit 25.11.2026 dabei, die Regel liegt als `InstallationViews` im Core):** Heizung, Sanitär, Lüftung und Elektroinstallation,
  gebunden an die Räume der Architektur, mit Grundriss, Schnitt und Schema (Strang) derselben Installation (der
  Ansichtswechsel für Baugruppen gilt).
- **Stückliste aus der Folie (P2, in COM erledigt am 24.11.2026):** ein Tabellenelement, das die Teile der Folie oder Auswahl auflistet (Typ,
  Kennwerte, Bezugszeichen) und sich mit den Teilen aktualisiert; für technische Abbildungen und Getriebefolien.
- **Maß zwischen Teilen (P2, in COM erledigt am 24.11.2026 für zwei Teile):** zwei Teile wählen → Achsabstand, Spalt oder Winkel als mitlaufendes Maß.
- **Folienweiter Stil (P2):** Linienbreiten nach ISO-128-Gruppen, Schwarzweiß-Modus, Farbakzente je Modul, auf
  alle Elemente der Folie auf einmal.
- **Mathematik & Geometrie (P3, erledigt 25.11.2026, Modul `math`, docs/de/modules/geometry.md):** Koordinatensysteme,
  Funktionsgraphen, Vektoren, Winkel, Dreiecke und Kreise, Konstruktionen für Lehrfolien (18 Typen, 32 Elemente).
- **Handskizzen-Look (P3):** wahlweise skizzenhafte Darstellung desselben Modells für Workshop-Folien.
- **Optik (P3, Idee 25.11.2026):** Linsen, Spiegel, Prismen, Strahlteiler, Lichtquellen und Detektoren mit
  Strahlengängen, die den Elementen folgen – häufig in technischen Abbildungen und Lehrfolien.
- **Zeit- und Ablaufdiagramme (P3, Idee 25.11.2026):** Signal-Zeitdiagramme und Schritt-/Übergangsdarstellungen (in
  Anlehnung an GRAFCET), verknüpft mit den Kennzeichen der Elektro- und Fluidmodule.

## Plan 21.11.2026: Interaktion, Module und Elemente

Mit dem Maintainer nach der COM-Feinschliff-Runde vereinbart. Prioritäten: **P1** als Nächstes, **P2** danach, **P3**
später. Jeder Punkt kommt zuerst in Core/Engine, dann COM, dann Web, dann LibreOffice (Host-Reihenfolge unverändert).

### Interaktionsmechanismen und UX-Konzepte

Stand 21.11.2026 (COM): Die einheitliche Liniensprache (verlängern, weiterzeichnen, Ecken, Abzweige inkl. Wand-T-Stöße,
teilen, verbinden), Bau-Griffe für Zahnräder, Wellen und Maschinen (inkl. Welle strecken) und freies Andocken von
Beschriftungen auf Flächen sind erledigt und in PowerPoint geprüft, ebenso Umschalt-15°-Schritte für Linien und Kreuzungen
von Leitungen und Rohren (automatische Brücke, Verbinden-Symbol). Engine/Web folgen. Prüfung von Ankern, Kontakten,
Randbedingungen und Verbindungen je Element und Ansicht am 21.11.2026 erledigt (Bericht aus
`AnchorAuditTests`): Maschinenschnitte bekommen Naben in Seiten- und Schemaansicht und führen ihre Welle, Heizungs- und
Sanitärsymbole bekommen Rohranschlüsse, Rohrleitungen im Grundriss die Liniensprache, Zahnräder in Seitenansicht kämmen
nur mit Seitenansichten auf paralleler Achse quer zur Achse (der Teilkreis trägt die Achse, `Anchor.SidePitch`).

- **P1 – Eine Liniensprache für alles Linienartige.** Was Leitungen schon können (Ecken, Abzweige), geht überall, wo es
  sinnvoll ist, mit denselben Griffen und Regeln:
  - *Verlängern / Weiterzeichnen:* ein „+“ an jedem freien Ende; Ziehen verlängert die Linie, Klick zeichnet weiter
    (Klick-Klick setzt Ecken, Esc oder Doppelklick beendet, Fangen und Andocken wie gewohnt). Leitungen, Rohre, Straßen
    (Karten und Fahrzeug), Flüsse, Bahnlinien, Routen, Trajektorien, Polylinien, Wände, Schnittlinien.
  - *Abzweigen:* Leitungen, Rohre, Straßen, Bahnlinien (für Leitungen, Rohre, Kartenstraßen erledigt); Wände bekommen
    T-Stöße (eine abzweigende Wand schließt an die Wand an, an der sie beginnt); Riemen und Ketten eine dritte Scheibe
    (umschlingen).
  - *Ecken:* einfügen, ziehen, entfernen für Wände (eine Ecke = zwei verbundene Wände), Schraffurflächen,
    Kartenflächen, Fahrstreifen.
  - *Wellen:* Ende ziehen streckt (Teile bleiben an ihrem Platz), „+“ am Ende setzt den nächsten Wellenabschnitt
    (abgesetzte Welle, Kupplung oder Lager am Stoß); Welle teilen; ein Zahnrad am Wellenende verlängert sie.
  - *Verbinden und Teilen:* ein Ende auf ein Ende derselben Art ziehen verbindet beide Linien; eine Linie an einer Ecke
    teilen (Schere in der Leiste).
- **P1 – Live-Vorschau der Kopplung beim Ziehen:** Eingriffspartner skalieren und Riemen strecken sich schon im
  Geisterbild (heute erst beim Loslassen); mitlaufende Teile werden hervorgehoben.
- **P1 – Einfügen per Tippen:** ein Suchfeld am Mauszeiger (Strg+Leertaste oder Leistenknopf), das das gewählte Element
  am Zeiger in der Ansicht der Auswahl einfügt; zuletzt benutzte und Favoriten zuerst.
- **P2 – Baugruppen als Bibliothekselemente:** Auswahl (mit Kopplungen, Bezugszeichen, Ansichten) als eigenes
  Bibliothekselement speichern; Start-Baugruppen: zweistufiges Getriebe, Planetenstufe, E-Antrieb (Batterie –
  Wechselrichter – E-Maschine – Getriebe – Räder), Riementrieb, Hydraulikzylinder-Kreis, Raum mit Tür und Fenster,
  Kreuzung mit Fahrstreifen.
- **P2 – Mehransichten-Verknüpfung:** dasselbe Teil in Schema-, Seiten- und Stirnansicht auf verschiedenen Folien oder
  Einheiten teilt seine Identität; Zähnezahl oder Größe in einer Ansicht ändert die anderen mit.
- **P2 – Ziehen zum Simulieren:** einen Antrieb (Kurbel, Welle, Zahnrad) auf der Folie ziehen, und Getriebe bzw.
  Koppelgetriebe bewegen sich mit der richtigen Übersetzung; Stellungen als Geisterbilder oder Morph-Folien festhalten
  (COM-Animation vorhanden).
- **P2 – Fang-Beschriftungen und Maße:** kleines Etikett am Fangziel („Teilkreis“, „Achse“, „Pin 2“) und Live-Abstand
  und -Winkel zu Nachbarn beim Ziehen (wie in Design-Werkzeugen).
- **P2 – Format übertragen für Semantik:** Ansicht, Parameter und Stil von einem Element auf andere desselben Typs
  übertragen.
- **P2 – Operationen über die Auswahl:** bei mehreren Einheiten: Mitten auf einer Achse ausrichten, gleiche Abstände
  entlang einer Linie, gleiche Größe, Bezugszeichen in Leserichtung neu nummerieren, alle Verbindungen lösen/koppeln.
- **P2 – Tastatur:** Tab springt durch verbundene Elemente, Pfeiltasten verschieben mit Kopplung, Umschalt+Klick auf
  ein Schloss löst alle Verbindungen der Auswahl.
- **P3 – Varianten und Zustände** (Spezifikation §7): vorher/nachher, Betriebszustände; Sichtbarkeit je Variante; Folie
  je Variante.
- **P3 – Automatisches Layout und Routing für Diagramme:** Schichtenlayout, das manuelle Platzierung respektiert;
  Verbinder, die Formen ausweichen; Brücken an Kreuzungen.
- **P3 – Abbildungs-Ablauf in den Hosts:** Nummerierungsassistent über Figuren, Preflight-Bereich mit Sprung zum Befund
  (Preflight-Regeln gibt es im Modul Abbildungen), Blattlayout für Figuren.
- **P3 – Import:** SVG/DXF-Umrisse als schraffierbare Flächen, GeoJSON/GPX für Karten, CSV für Diagramme.

### Getriebe selbst bauen (Maintainer 21.11.2026)

Stand 21.11.2026 (Core + COM): Steg als Teil mit Bolzen und Bau-„+“, Planeten passend zu Sonne/Hohlrad, 2–8 Planeten,
Stufenplaneten, Zerlegen von Planetensätzen (Stirnansichten), Kegelräder mit Spitzen-Griffen (Winkelpaare, Differential aus
Einzelteilen) erledigt. Inzwischen erledigt: Kopplung von Kegelradpaaren, Zerlegen des Schema-Satzes und des
Differentials, Getriebe bewegen, das Differential in den Drehzahlen des Getriebezugs, Planetenpaare (Ravigneaux-Satz,
24./25.11.2026).

- **P1 – Planetenträger (Steg) als eigenes Teil:** Stirnansicht mit 2–8 Armen oder Scheibe und Planetenbolzen auf einem
  Radius, Seitenansicht mit den Bolzen als Achsen; Planeten docken an den Bolzen an und werden mitgenommen; Bau-„+“ an
  freien Bolzen (Planet) und in der Mitte (Welle); Option „fester Steg“ (gestellfest, Gehäusesymbol), Stege, die keine
  Wellen sind.
- **P1 – Planetensätze frei gestalten:** Planetenanzahl 2–8 (heute 3–6), mehrere Planetenreihen, Stufenplaneten (zwei
  Verzahnungen auf einem Planetenbolzen, sonnen- und hohlradseitig), Planetenpaare (Ravigneaux-artig), zusammengesetzte
  Sätze; einen Satz in Sonne, Planeten, Hohlrad und Steg „zerlegen“, damit jedes Teil einzeln bearbeitet und gekoppelt
  werden kann.
- **P1 – Kegelräder und Differentiale aus Einzelteilen:** Kegelradpaare kämmen in der Seitenansicht über rechtwinklige
  Achsen; das Bau-„+“ an einem Kegelrad bietet das Gegenrad unter 90°; ein Differential aus Gehäuse/Steg, zwei
  Achswellenrädern und zwei oder mehr Ausgleichsrädern, auch als Start-Baugruppe.
- **Erledigt 21.11.2026 (Core + COM): Koppelgetriebe selbst bauen** — Glieder docken an Gelenken, Gestellpunkten,
  Gelenksymbolen und Schiebern an, Bau-„+“ an freien Gelenken, Freiheitsgrad in der Leiste, Ziehen im Bewegungsmodus bei
  konstanten Längen (siehe Host-Doku). Viergelenk, Schubkurbel, Kniehebel, Schnellrücklaufgetriebe und
  Kreuzschubkurbel lassen sich in ein selbst gebautes Koppelgetriebe zerlegen; Glieder bieten Kulissen (Gleitstein im
  Schlitz) (21.11.2026). Inzwischen erledigt: Einzelteil Kurvenscheibe mit Kurvenkontakt und Zerlegen des
  Kurvengetriebes, Grenzen/Zwischenlagen/Koppelkurven für selbst gebaute Ketten, Engine/Web (24./25.11.2026). Offen:
  Zahnradgelenke in Ketten.
- **P1 – Koppelgetriebe selbst bauen (Maintainer 21.11.2026: „es gibt nur vordefinierte“):** Glieder, Gelenke und
  Gestelldrehpunkte gibt es als Einzelteile, aber Gliedenden docken nicht aneinander an, und nur die vordefinierten
  Getriebe (Viergelenk, Schubkurbel …) bewegen sich. Plan: Gliedenden docken an Gelenken anderer Glieder an (Anbindung an
  einen Punkt eines Punktobjekts, folgt ihm); Glieder, Gelenke, Gleitsteine und Gestelldrehpunkte bilden eine Kette, die
  die Engine erkennt (Graph), mit live angezeigtem Freiheitsgrad (Grübler); Bau-„+“ am freien Gelenk eines Glieds
  (nächstes Glied, Gestelldrehpunkt, Gleitstein, Kurvenstößel); ein Gelenk oder eine Kurbel auf der Folie ziehen, und die
  Kette bewegt sich bei konstanten Gliedlängen (allgemeiner 2D-Zwangsbedingungslöser statt der geschlossenen Lösungen je
  Getriebe); Grenzen, Zwischenlagen, Koppelkurven und Animation als Folien für jede Kette; vordefinierte Getriebe werden
  Start-Baugruppen, die sich in ihre Glieder zerlegen lassen.
- **Erledigt 21.11.2026 (Core + COM): Getriebe live per Ziehen im Bewegungsmodus bewegen** (siehe Host-Doku);
  Koppelgetriebe drehen ihre Antriebskurbel. Offen: Folien-Animation von Getrieben als Extra für alles Bewegliche
  (Maintainer: Live-Ziehen zuerst), Ziehen zum Simulieren für selbst gebaute Koppelgetriebe.
- **P2 – Getriebe bewegen:** den Antrieb drehen (Zahnrad oder Welle auf der Folie ziehen), und jedes Rad dreht sich mit
  seiner Übersetzung (Zähne bleiben im Eingriff, Stege laufen um, Planeten wälzen ab); Übersetzungen auf Wunsch
  angezeigt; Animation als Morph-Folien wie bei den Koppelgetrieben (`ObjectType.AnimationFrames` für Getriebe). Heute
  animieren nur die Koppelgetriebe des Kinematikmoduls als Folien (Kreismenü); Ziehen zum Simulieren ist für beide offen.

### Neue Module

- **P1 – Diagramme/Kennlinien (`chart.*`, Spezifikation §6.12):** XY/Linie/Punkte/Balken, Kennlinien
  (Drehmoment–Drehzahl, Wirkungsgradkennfeld), Bode-Diagramm, Toleranzbänder; Daten eintippen oder aus Excel einfügen;
  schwarz-weiß-tauglich.
- **P2 – Verfahrens- und Wärmetechnik (`process.*`, erledigt 25.11.2026):** R&I-Fließbild über die Fluidtechnik hinaus (Behälter, Kolonnen,
  Wärmetauscher, Pumpen, Messstellen mit Kennzeichnung), thermodynamische Kreisprozesse (T-s-, p-v-, p-h-Diagramme),
  Klimatechnik.
- **P2 – Energiesysteme (`energy.*`, erledigt 25.11.2026):** PV, Wind, Batteriespeicher, Ladegerät/Wallbox, Netzanschluss, Wasserstoff,
  Übersichtsschaltpläne über Spannungsebenen.
- **P2 – Robotik (`robot.*`, erledigt 25.11.2026):** Arme aus Kinematik-Gelenken, Koordinatensysteme, Greifer, Arbeitszellen,
  Reichweitenhüllen, Schutzbereiche.
- **P3 – Netzwerke & IT (`net.*`):** Server, Cloud, Router, Switches, Topologien, C4-Kontext-/Container-Diagramme.
- **P3 – Optik & Physik (`optics.*`):** Strahlen, Linsen, Spiegel, Prismen, Wellen, Felder.
- **P3 – Zuverlässigkeit & Systems Engineering:** Fehlerbäume, FMEA-Blöcke, SysML-artige Blöcke und
  Anforderungsverknüpfungen.
- **P3 – Projektdiagramme:** Gantt/Zeitstrahl, Mindmap, Organigramm.

### Fehlende Elemente in bestehenden Modulen

- **Mechanik (P1):** Kugel- und Trapezgewindetrieb (Mutter folgt der Spindelachse), Freilauf, Drehmomentwandler,
  CVT-Variator, Wellgetriebe (Harmonic Drive), Zykloidgetriebe, Getriebegehäuse-Umriss, Ölsumpf und Ölstand, Parksperre.
- **Maschinen (P2):** Batteriepack aus Modulen/Zellen, Bordlader, Stromschienen, Kabel/Phasenleitungen,
  Wechselrichter-Topologie im Detail (Halbbrücken), Kühlkreislauf um den E-Antrieb.
- **Elektrik (P2):** SPS mit E/A-Karten, Motorstarter, Sensorfamilie (Temperatur, Druck, Hall, Position),
  Steckerbelegung, Kabelbaumsegmente mit Längen.
- **Fluid (P2):** Einbauventile, Proportional- und Servoventile, Ventilblock, Schnellkupplungen, Filter mit Bypass und
  Verschmutzungsanzeige.
- **Architektur (P2):** Dächer (Grundriss und Schnitt), Maßketten für Wände, Elektro-/HLK-Ebene an Räume gebunden,
  Garten und Landschaft.
- **Fahrzeug (P3):** Manöver-Vorlagen (Spurwechsel, Überholen, Abbiegen, Einparken), V2X, weitere Verkehrszeichen,
  Innenraum (Sitze, Anzeigen, Bedienelemente).
- **Kinematik (P3):** Zahnrad- und Riemengelenke, Kurvenscheiben-Generator, Parallelroboter (Delta), Malteserkreuz.
- **Diagramme (P3):** Sequenz-Fragmente (alt/loop/opt), Verteilungsknoten, C4 (oder in `net.*`).
- **Beschriftung (P3):** Tabellen, vergrößerte Einzelheit mit Verknüpfung zur Quelle, Revisionswolken.

## Offene Punkte

### Schlösser und Eingriffsebene (05.12.2026, abgenommen 24.12.2026)

- **Erledigt (Core, Engine, COM, Web):** Ein Zahnrad im Eingriff bleibt in Seitenansichten in seiner Eingriffsebene (quer
  zur Achse gezogen ändern sich Achsabstand und beide Durchmesser; mit Alt oder offenem Schloss gleitet es); ein
  schematischer Planetenträger gleitet auf seinen Bolzen und ändert seine Breite um den Planeten herum; Roboterwerkzeuge
  und andere montierte Teile haben ein Schloss, das sie löst; ein auf ein Ritzel gezogenes Hohlrad rastet in den Eingriff
  ein, nicht nur das Ritzel ins Hohlrad; unterbrochenes Ziehen endet in COM und Web sauber.
- **Geprüft:** in PowerPoint unter Windows mit den Szenarien `side-locks`, `mount-lock-cycle` und `module-lock-cycle` (je
  ein Element aus 19 Modulen); in der Web-Entwicklerseite mit echten Mausereignissen (Edge ohne Fenster: axiales und
  radiales Ziehen, Alt, Rückgängig, offenes Schloss, verlorener Fensterfokus).
- **LibreOffice (24.12.2026, erledigt):** `integration_test.py --only locks` bestand 9 Prüfungen in LibreOffice 24.2.7.2
  unter Linux ohne Fenster: Eingriffsebene, beide Durchmesser bei radialem Verschieben, Alt, offenes Schloss,
  Planetenträger, montierter Greifer. Verschoben wurde über UNO, nicht mit der Maus
  ([Einzelheiten](hosts/libreoffice.md#schlösser-und-eingriffsebene-24122026)).
- **Offen:** Ziehen mit der Maus in einem LibreOffice-Fenster; PowerPoint im Browser gehört zur
  [Release-Abnahme](#release-abnahme-für-01).
- **Startzeit im Web (24.12.2026, erledigt):** Die Bibliothek zeichnet und lädt beim Start nicht mehr alle rund 1.800
  Vorschaubilder, sondern nur die nahe am sichtbaren Teil der Liste
  ([Einzelheiten](hosts/office-web.md#vorschaubilder-bei-bedarf-24122026)). Gebaute Entwicklerseite in Edge ohne Fenster
  und ohne GPU, auf einem durch andere Programme ausgelasteten Rechner: vorher nach 91 s bedienbar, jetzt nach 13–14 s
  (derselbe Lauf). Das Szenario `review-sidebar` prüft die Zeichnungen in der Seitenleiste von PowerPoint.
- **Erster Engine-Aufruf (24.12.2026, erledigt):** Der Aufbau der Module dauerte in WebAssembly 11,1 s, davon 8,9 s in der
  Robotik-Bibliothek: Jeder Roboterarm berechnete seine Standardgröße, indem er seine Bewegung durchlief, und das für jede
  Variante erneut. Die Größen sind jetzt fest hinterlegt, ein Test rechnet sie nach. Die Registry liest jedes Modul einmal,
  statt für jedes Modul alle vorherigen erneut anzumelden. Alle Module zusammen brauchen jetzt 2,1 s; die Weboberfläche ist
  nach 7,5 s statt 11,3 s bedienbar (derselbe Lauf). Das PowerPoint-Add-in baut seine Module mit demselben Code auf.
- **Listeneinträge der Bibliothek (24.12.2026, erledigt):** Die Bibliothek legt beim Start 60 ihrer rund 1.800 Einträge an
  und die nächsten beim Blättern ([Einzelheiten](hosts/office-web.md#vorschaubilder-bei-bedarf-24122026)). Aufbau und
  Layout der Liste dauerten vorher rund 165 ms, jetzt 7 ms, mit 421 statt 12.530 Elementen in der Seite (gebaute
  Entwicklerseite, Chromium ohne Fenster unter Linux; dieser Rechner ist schneller als der der obigen Zahlen, daher nur
  innerhalb eines Punktes vergleichen). `review-sidebar` ist an die kürzere Liste angepasst und seitdem nicht in
  PowerPoint gelaufen.
- **Roboter im Web (24.12.2026, erledigt):** Die Bewegung eines Roboterarms wird je Parametersatz und Ansicht einmal
  durchlaufen statt bei jedem Zeichnen, und die Grenzen des Durchlaufs werden aufsummiert, ohne jeden Umriss aufzubauen
  ([Einzelheiten](modules/robotics.md)). Das Ziehen eines Knickarms dauerte in WebAssembly vorher 171–223 ms je Schritt,
  jetzt rund 10 ms, das Ziehen eines Gelenkgriffs vorher 269–339 ms, jetzt 19–38 ms. Die Antworten der Engine sind für
  alle sieben Arme unverändert.
- **Offen, Startzeit im Web:** Den größten Teil des Starts macht jetzt der erste Engine-Aufruf aus (Aufbau der Module),
  rund 0,75 s von 1,2 s bei gefülltem Cache im selben Chromium ohne Fenster, danach der Katalog mit 0,2 s. Den Start in
  PowerPoint im Web messen und `review-sidebar` in PowerPoint ausführen.

### Bibliotheksrunde vom 26.11.2026 (Lückenanalyse: Elemente, Verbindungen, Logik, Kombinationen)

Eine Lückenanalyse über alle 21 Module (rund 660 Typen) führte zu zwei Runden von Ergänzungen, alle auf `main` mit
Unit-Tests und Moduldoku EN/DE:

- **Kombinationen über Modulgrenzen:** gleichwertige Medien (`PortMedia.Equivalents`: `thermal.heat`≡`heating`,
  `process.water`≡`water`, …; neue Medien `air.compressed`, `refrigerant`, `vacuum`, `optical`, `mech.shaft`) und
  Werte über Modulgrenzen (`NetKeys` U, I, P, f, n, T, V̇, ṁ, p, θ an Übergängen: PV-String → Kabel → Lampe,
  Prozesspumpe → Heizkörper, Energie-Wärmepumpe → Gebäudeheizung). Antriebswellen an Pumpen, Lüftern, Verdichtern,
  Turbinen und Hydromotoren aus Prozess und Fluidtechnik (ein Motor treibt eine Pumpe: n, T, P geteilt);
  Wellenstränge im Kern (`ShaftLines`, wiedereintrittsfestes `Coupling.Graph`); Riemen über beliebig viele Scheiben
  (`ISpanRoute`); Riemenscheiben kämmen nicht mehr wie Zahnräder; `ObjectType.HasDependents` (verschobene
  Kennlinienquellen und Linsen behalten in PowerPoint ihre Form).
- **Neue Elemente:** Elektronikbauteile (Heißleiter/Kaltleiter, LDR, Varistor, Schottky/TVS, Brücke, Quarz,
  Optokoppler, Triac, Diac, JFET, Spannungsregler, Messgerät, Hubmagnet); Armaturen, Zähler, Pufferspeicher,
  Solarkollektor, Klappen und Split-Klimagerät der Haustechnik; Ventile und Apparate in Prozess und Fluidtechnik;
  Industriegeräte im Verteiler (Motorschutzschalter, Überlastrelais, NH-Trenner, Frequenzumrichter, SPS-Baugruppe,
  Sicherheitsrelais, Phasenschiene, Abdeckstreifen); Fehlerbäume mit Wahrscheinlichkeiten, SFC/GRAFCET, Ishikawa,
  Mindmaps; Umlenkrolle, Spanner, Sicherungsring, Stift, O-Ring; Form- und Lagetoleranz, Bezug, Oberflächen- und
  Schweißzeichen, Änderungswolke, Kettenmaß; Kreis-/Ring-, Polar-, Sankey-, Gantt-, Box- und Histogrammdiagramme;
  Malteserkreuz, Klinkengesperre, Sechsgelenk, Pantograph; Linearachse, Werkzeugwechsler, Kraft-Momenten-Sensor,
  Kamera, Schweißzange, Klebedüse, Energiekette; dicke Linse, Scanspiegel, Lichtleiter, Polarisator und
  Verzögerungsplatte (Jones-Vektoren), Spektrometer; Aufzug, Rampe, Geländer, Schacht, Deckenöffnung, Dach;
  Körper im Schrägbild, Kreissektor, Venn-Diagramm, Wahrscheinlichkeitsbaum, Pythagoras-Figur; Wasserkraft und
  Pumpspeicher.
- **Neue Logik:** Lasten, Phasen und Prüfungen im Verteiler (`sw.load.rating`, `sw.rating.cable`,
  `sw.phase.imbalance`); Auflagerkräfte mit Querkraft- und Momentenlinie; Werte an Viergelenk und Schubkurbel
  (Grashof-Abstand, Übertragungswinkel, Schwingwinkel, Zeitverhältnis, Prüfung `kin.transmission`, Kennliniensatz
  `transfer`); Traglast- und Reichweitenprüfung am Roboter; Raumfläche, -höhe und -volumen; Energie-Wärmeanschlüsse,
  Elektrolyseur, Brennstoffzelle, BHKW und Ladezeit; Federrate der Drehfeder.
- **Doppeltes zusammengelegt:** Hausinstallations-Elemente des Verteilers weichen `elec.house.*` /
  `bs.elec.appliance`; der RLT-Ventilator weicht `process.fan`; RLT-Abschnitte und der R&I-Motor sind unterscheidbar
  benannt.

Aus dieser Runde noch offen:

- Am selben Tag in einer dritten Runde erledigt: Hausgeräte aus der Galerie in Verteiler-Berichten und Lastsummen;
  verträgliche Mount-Ids (`Anchor.Accepts`, keine Probe-Heuristik mehr in der Robotik) und Riemenscheiben, die weder
  kämmen noch als Zahnräder einrasten; Vor- und Rücklauf an einem fremden Anschluss bleiben getrennt
  (`NetSpec.Medium`/`Leads`); Raumwerte speisen Luftdurchlässe und eine Heizlast-Schätzung (Enthaltensein,
  `bs.room.link`, Prüfung `heat.roomload`); Textwerte (Grashof-Klasse, schreibgeschützt in COM, Web und LibreOffice:
  `VarInfo.readOnly`); Matplotlib-/pgfplots-Export der Präsentationsdiagramme, Import von `hist`/`boxplot`,
  Kalenderdaten im Gantt-Diagramm; Werte für Schwungrad, Wellgetriebe, Zykloidgetriebe, Differential, Ravigneaux
  (Drehzahlen), CVT und Zahnstange, Rutschkupplung, Werte für Malteserkreuz und Sechsgelenk; Routenlänge und
  Fahrzeit, Haltestellen, Brücken, Tunnel, Höhenlinien; TTC und Anhalteweg mit Prüfungen, V2X, Rollstuhl,
  Straßenbahn; automatische Bezugszeichen, Varianten (10a, 10'), Achsen für Explosionsansichten, Oberflächen-
  schraffur und drei neue Vorabprüfungen.
- Am selben Tag in einer vierten und fünften Runde erledigt: Getriebesätze, CVT und Zahnstange mit ihren Wellen und
  Ritzeln verknüpft (Glied-Anschlüsse, Bewegung über `IGearUnit` mit Willis-Gleichung/Übersetzungen, Verschiebung der
  Zahnstange, Einrasten an der Wälzgerade `AnchorRole.PitchLine`, angedockte Glieder in `ShaftLines` im Kern);
  Gaswerte für Verdichter und Turbinen (Gastabelle κ/R, π, isentroper Wirkungsgrad, Austrittstemperatur, Leistung und
  spezifische Arbeit `w`, Prüfungen `gas.*`, `process.efficiency`; Quelle [S40]), ein Prozess-Generator und ein
  Generatorbetrieb für E-Maschinen; Fresnel-Verluste und Vergütung, teilweise Polarisation (Kohärenzmatrix),
  Brewster-Winkel und Totalreflexion, Strahlteiler und Glasplatte/Brewster-Fenster, Geisterreflexe; Wertekarten der
  Optik (Leistung und Wellenlänge der Quelle, Leistung/Anteil/Polarisation am Detektor, Linsengleichung und Zwei-Linsen-
  System, dicke Linse; Ergebnisse der Strahlverfolgung schreibgeschützt über `VarDef.ReadOnly`; Größenart
  `opticalPower` in dpt; Quelle [S41]); Balken mit Momenten, Dreiecks- und Trapezlasten, Gerber-Gelenken, statisch
  unbestimmte Träger (Steifigkeitsverfahren, EI konstant), Biegelinie und Normalkräfte, „An Träger anpassen“;
  Sankey-Codeexport und Import aller Präsentationsdiagramme (matplotlib und pgfplots/TikZ); Piktogramme für
  Verkehrsmittel und Phasen im Verteiler; „Alle Teile nummerieren“ ohne Auswahl in allen Hosts, fortlaufend über
  Folien/Seiten, gleiche Teile behalten ihre Nummer, Vorabprüfung über Seiten; Werte für RC/RL, Spannungsteiler,
  Operationsverstärker und Transistor als Schalter; Leitungsverluste, Drosselblende, Hydraulikaggregat und
  Luftverbrauch in der Fluidtechnik; Druckverlust in Rohr und Kanal, Ausdehnungsgefäß, Warmwasserauslegung und
  hydraulische Weiche in der Haustechnik.
- Am selben Tag in einer sechsten Runde erledigt: Zeigerwerte für eine Wechselstromquelle (|Z|, φ, Ströme und Phasen
  je Element), Resonanz mit Güte und Bandbreite, S/P/Q und cos φ, Werte von Motor/Generator mit Stern-Dreieck-Anlauf,
  Spannungsfall der Leitung (`elec.cable.drop`, `elec.ac.resonance`); aufsummierte Druckverluste gegen die
  Pumpenförderhöhe (ungünstigster Heizkreis) und den Versorgungsdruck (Fluid-Zylinder), Einzelwiderstände über ζ, kv
  oder einen Datenblattpunkt, Dichte und Viskosität des Wassers aus der Temperatur; Werte für gewölbte Spiegel, Prismen
  (minimale Ablenkung, Abbe-Zahl), Gitter (Größenart `lineDensity`), Bestrahlungsstärke am Detektor (Schätzung) und
  Systeme mit dicker Linse; Anschlüsse an Hohlrad, Differentialkorb und Steg, ein Ritzel, das an einer festen
  Zahnstange abrollt, Außenverzahnung am Hohlrad; Ladezustand und Restlaufzeit der Batterie, PV-Jahresertrag,
  Netzanschlusspunkt mit Einspeisegrenze, Eigenverbrauch und Autarkie; Kurzschlussschätzung an der Verteilung mit
  Prüfungen für Abschaltbedingung, Schaltvermögen, Selektivität und FI-Typ; Netzpläne mit kritischem Pfad,
  BPMN-Ereignisse, -Datenobjekte und -Flüsse, UML-Pseudozustände.
- **Noch offen:** ein Kern-Hook, der ein Objekt mitwachsen lässt, wenn sich sein Nachbar ändert (Kasten der Balkenlinie
  unter einem breiteren Träger); Stern-Dreieck-Umwandlung von Impedanzen, Wechselstromberechnung mit mehreren Quellen
  oder einer Trafo-Sekundärwicklung als Einspeisung; Radiometrie über die Schätzung hinaus, Systemwerte für drei und mehr
  Linsen oder Spiegel, Gitter bei schrägem Einfall; PV-Ertrag über den Wechselrichter in die Netzbilanz;
  Schleifenimpedanz der Endstromkreise und echte Auslösekennlinien; Kanalnetze gegen die Ventilatorpressung;
  Ravigneaux-Momente, Kegelritzel am Tellerrad; Ausführen des
  exportierten Diagrammcodes mit LaTeX/matplotlib (weder auf dem Build-Rechner noch in der CI vorhanden); das Web-Add-in
  in der COM-Seitenleiste sieht beim Nummerieren nur die angezeigte Folie.
- Am selben Tag in einer siebten Runde erledigt: Treppenwerte mit Schrittmaßregel (`arch.stair.steprule`, [S42]),
  Rampenhöhe, Wandflächen, U-Wert und Transmissionsverlust, Raum- und Tür-/Fensterlisten mit Flächensummen;
  Dreieckswerte (Sinus- und Kosinussatz, [S43]), mitlaufende Konstruktionen an Punkten (Inkreis, Umkreis,
  Mittelsenkrechte, Winkelhalbierende, Tangenten), Fläche und Schwerpunkt von Vielecken, Kegelschnitte; ebene 2R/3R-Arme
  mit Vorwärts- und Rückwärtskinematik, Flanschmoment, Greif- und Vakuumkräfte ([S44]), Pneumatikanschlüsse an
  Greifern; Geschwindigkeiten und Beschleunigungen von Getrieben, Momentanpol, Kurvenwerte mit Druckwinkel, Kurbeln an
  Wellensträngen; Fahrwiderstand und Leistung, Wendekreis, Reichweite, Sensorreichweite ([S45]); Flächen,
  Entfernungen, Höhen aus Höhenlinien und Profile in Karten, Prüfung der Maßstabsleiste; Synchrondrehzahl und Schlupf,
  Hochlaufzeit mit reduzierter Trägheit; Einheiten kWh/m² und kWh/kWp für PV; Ausgangsbeschriftungen und
  Schrittnummern im Flussdiagramm (`RendersFromNeighbours`: Kästen zeichnen nur bei eingeschalteter Nummerierung aus
  ihren Nachbarn neu); BPMN-Schnellhinzufügen mit Sequenzflüssen.
- **In einer achten Runde erledigt:** ein Werteanschluss am Frequenzumrichter, der f, U und P an den angetriebenen Motor
  gibt (Prüfungen `sw.vfd.rating`, `sw.vfd.range`, `mach.speed.max`); Umbruch der Wertebeschriftung in schmalen Kästen;
  Größenarten `angularAcceleration` (α₃, α₄ am Viergelenk) und `energyPerDistance` (kWh/100 km für den Verbrauch, alte
  „kWh“-Texte laden weiter).
- **Nach Runde sieben außerdem noch offen:** IE-Effizienzklassen; Gruppenantriebe an einem Umrichter;
  Fahrwiderstand → Motorleistung und Routenlänge → Reichweite über Modulgrenzen; wandbezogene Maßketten,
  Fenster-U-Werte in der Raumheizlast; Satzfiguren der Geometrie; Taktzeit von Robotern aus Achsgeschwindigkeiten.
- **Sichtprüfung in PowerPoint:** die neuen Elemente sind per Unit-Test und gerasterter Galerie geprüft; die
  PowerPoint-Szenarien decken Andocken, Werte und verknüpfte Diagramme ab, nicht jedes neue Symbol.

### Nach dem Lauf vom 26.11.2026 (Stand für den eigenen Test des Maintainers)

Am 26.11.2026 erledigt und auf `main`: Calc 3–6 in der Engine (Calc 5 verknüpfte Diagramme und Calc 6 Rechenblatt auch in
COM), das Modul Verteiler mit fünf Exporten, Farbe nach Medium und Bezeichnungen folienübergreifend (COM), Griffe für
Maße, Roboter, Getriebe, Geometrie und Optik, live mitlaufende Strahlen und Bilder, „+“ zwischen Tabellenzeilen und
-spalten, größere Bedienelemente, Hinweis beim ersten Mal, Web-Gleichstand des Bedienkonzepts (zwei Runden) und
LibreOffice-Gleichstand (Klapplisten, acht Kontextplätze, Werte-Panel, Rechner, Code-Import, Verbundene auswählen,
Schein, Einfügestellen). Noch offen:

- **Sichtprüfung:** die neue Bedienung im Web-Add-in (Leiste, Kreismenü, Schein, Griffe, Wertekarte, Rechenblatt) hat
  nur Unit-Tests – in der Entwicklerseite und in PowerPoint (Web) prüfen. LibreOffice wurde mit seinen eigenen
  UI-Smoke-Tests geprüft.
- **Calc 6:** COM, Web und LibreOffice bieten änderbare Grenzwerte für unterstützte Prüfungen, eine Quellenansicht zum ausgewählten Element sowie Stummschalten, Einheitenvorlieben und Rechenblatt. Die [Hostmatrix](hosts/capability-matrix.md) führt die Abnahmenachweise gesondert auf.
- **Calc 5:** COM und Web implementieren die Live-Vorschau beim Ziehen des Betriebspunkts. Ändert sich ein verbundenes Nachbarelement, werden die betroffenen verknüpften Diagramme neu ausgewertet. Prozess- und Heizungsumwälzpumpen vergleichen Drehzahlen anhand der [Affinitätsgesetze](modules/charts.md) an derselben Anlagenkennlinie. Offen sind unter anderem gemessene Wirkungsgradkennfelder und PV-Kennlinien bei anderer Einstrahlung und Temperatur.
- **Farbe nach Medium und Bezeichnungen:** in COM, Web und LibreOffice (26.11.2026); Fortsetzungsmarken auf anderen
  Folien aktualisieren sich, wenn ihre Einheit neu gezeichnet wird; LibreOffice Draw ist für Fortsetzungen noch nicht
  ausgeführt.
- **Web:** Teilen und Abzweigen auf der Entwicklerseite und in PowerPoint im Browser prüfen. Neue Objekte kommen
  über „Einfügen“ auf die Folie. Die Windows-Prüfungen zu Office.js-Katalog, nativem Einfügen und Dateiaustausch
  stehen in der [Release-Abnahme](#release-abnahme-für-01).
- **Grenzen in LibreOffice (dokumentiert):** keine Ziehgriffe oder Griffe auf der Zeichenfläche (Erweiterungen bekommen
  keine Mausbewegungen), keine Options-Piktogramme in Klapplisten, leere Kontextplätze werden ausgeblendet statt
  ausgegraut.
- **Engine-Nacharbeit:** Modultypen behalten ihre eigenen `view.*`-Aktionen (von `Registry.Actions` ausgeblendet);
  Kloss-/Pumpen-/PV-Parameter für weitere Elementfamilien. Runde sechs umfasst den Spannungsfall auf Kabeln, Wechselstrom-Impedanz bei einer Quelle und Resonanz.

### Frühere Notizen

- **Skizzierte Kurven: Stützpunkte (25.11.2026, `CurveKeyPoints`):** Kurven speichern nur ihre Stützpunkte, mit der
  Auswahl „Detailgrad“ und der Zeichengeschwindigkeit als Hinweis (Zeitstempel der COM-Spur). Offen: das Szenario
  `chart-sketch` (Zeilenzahl, Klappliste Detailgrad) ist noch nicht in PowerPoint gelaufen; das Web-Add-in sendet noch
  keine Zeigerzeiten an `sketchCurve` (`[x, y, t]`); die Auswahl einer frisch skizzierten Kurve berechnet alle
  Auswahl-Vorschauen einmal (etwa 50–130 ms, danach zwischengespeichert).
- **Wellenpassung (25.11.2026, `ShaftFit`):** Teile passen sich beim Einfügen, beim Anbau am Achsende und beim Aufziehen
  an ihre Welle an; ändert sich der Wellendurchmesser später, werden die Teile darauf nicht nachgeführt (Zahnräder kämen
  aus dem Eingriff), und ein Ansichtswechsel der ganzen Baugruppe behält die Größen. Bei Schneckenrad und Freilauf
  weichen die Bohrungen der Stirnansicht nach einem Ansichtswechsel um etwa 7 % von Seiten-/Schnittansicht ab; Ansichten
  ohne Bibliotheksvorlage (Riemenscheibe seitlich, Kupplung seitlich, Scheibe Draufsicht) behalten beim Wechsel dorthin
  den Rahmen (`Registry.WithView`). Schemata von Planeten-/Ravigneaux-Satz, Schnecken, Hohlräder, Lagerungssymbole und
  die Untersetzungsgetriebe (Wellgetriebe, Zykloidgetriebe, CVT, Wandler) haben keine Bohrung. Der COM-Host muss
  `Fitting.PlaceNear` noch für die Live-Vorschau beim Einfügen aufrufen und `Fitting.Place` den Klickpunkt (`toward`)
  übergeben.
- **PowerPoint-UI-Szenarien (21.11.2026):** `tests/powerpoint-com` enthält elf Szenarien, übernommen aus den
  Testskripten der Sitzung; `explode-linkages` läuft grün (10 Prüfungen). Die übrigen zehn (quick-add, bar, gear-mesh,
  motor-shaft, build-ports, line-language, crossings, gear-trains, gear-motion, linkage-build) sind in dieser Form noch
  nicht gelaufen und brauchen evtl. Korrekturen an Bildschirmpositionen.
- **Stand 20.11.2026:** Engine-Kern, Engine-API und zwölf Module auf `main` (zuletzt Karten und Routen sowie
  Fluidtechnik; 826 Bibliothekselemente in 70 Kategorien, in PowerPoint geprüft).
- Core-Wünsche aus den Modulen Karten und Fluidtechnik (20.11.2026): gemeinsame Helfer für Anschluss-Routing/`ConnectToPort` (Elektro und Fluid doppeln sie) und
  Freiformen mit mehreren Teilpfaden; Grenzen mehrzeiliger Texte in `Prim.Bounds`; der gewählte Punkt für „Wegpunkt entfernen“. Erledigt am 20.11.2026:
  `IconIds.Pin`, `Medium`, `Actuation` (Piktogramme in COM und Web); `ObjectType.IsPart` (die Stückliste lässt
  Kartensymbole und Diagrammformen aus); `ObjectType.OnParamChanged` mit `Registry.SetParam` (Engine `setParam`,
  COM-Beschriftungsmenü; Fluid-Ventile behalten ihren Zeichnungsmaßstab). Erledigt am 21.11.2026: Leitungsabzweige – ein auf die Schiene einer
  anderen Leitung gezogenes Leitungsende hängt daran (`Attachments.For`, Schienen-Ids aus `Registry.PageAnchors`), folgt
  ihr (auch über COM-Einheiten hinweg), und Netzliste sowie Fluid-Verbindungsliste zählen es.
- UI-Symbole (Vorgabe des Maintainers, 20.11.2026): Symbole in Overlays, schwebender Leiste und Kreismenü sind abstrakte,
  saubere Piktogramme (ein einheitlicher Linien-Symbolsatz, z. B. „Strich-Schema“, „Schnitt“, „Stirnansicht“, „Spiegeln“),
  keine verkleinerten Abbilder des konkreten Elements, damit sie auch klein erkennbar bleiben. Module benennen je Ansicht/
  Aktion eine Symbol-ID (`ViewDef`/`ContextAction`); die Hosts zeichnen sie aus dem gemeinsamen Symbolsatz. Die
  Bibliotheks-Galerien dürfen echte Vorschaubilder behalten.
- Reihenfolge mit dem Maintainer abgestimmt (20.11.2026): erst das COM-Add-in fertigstellen, dann das Web-Add-in, dann LibreOffice.
- Web: Webspace-Paket (`scripts/package-webspace.ps1` → `dist/InventaSketch-Webspace` + ZIP): am 20.11.2026 erledigt –
  Einrichtungsseite erzeugt das Manifest für die eigene HTTPS-Adresse, `.htaccess`/`web.config`/robots, Downloads der
  vorhandenen anderen Fassungen. Offen: Test auf echtem Apache-/IIS-Webspace und Laden des Add-ins von dort.
- Wünsche an Core/Engine aus der Modularbeit: am 20.11.2026 erledigt (Rails, Vorrang für Befestigungs- und Pin-Fang,
  konzentrische Passung, Anbindung über Pin-ID; hohle Spitzen und Krähenfüße, Unterstreichung; Aktionen mit Eingabe und
  Dokumentzugriff, Änderungsmengen mit abhängigen Objekten, Planmaßstab, Größen je Ansicht; gemeinsamer
  AttachPoint/ReversePoints; ADR-0009). Nacharbeiten:
  - COM: native Verschiebungen (PowerPoint-Ziehpunkte, Pfeiltasten) zeichnen verankerte und abhängige Einheiten jetzt neu
    (20.11.2026); der Planmaßstab steht in schwebender Leiste und Kreismenü von Planelementen (21.11.2026); Einheiten des Web-Add-ins
    mit aufgeteilten Modell-Tags (`ISK_MODEL_2` … `ISK_MODEL_N`) werden gelesen (21.11.2026);
    Dokumentaktionen ändern nur die eigenen Objekte der Einheit; die schwebende Leiste zeigt bis zu drei wichtige Typaktionen mit
    aussagekräftigem Piktogramm (der Rest im Kreismenü).
  - Web: am 20.11.2026 erledigt – `combridge.ts` zeichnet nur die von `changed`/`dependents` betroffenen Einheiten neu;
    der Methodenvertrag in der Web-Host-Doku deckt `setPlanScale`, `input`, `changed`, `dependents`, Umwandlungen und
    Exporte ab.
  - Module: am 20.11.2026 erledigt – Ansichtswechsel nehmen die Proportionen aus den Bibliotheksvorlagen
    (Registry.WithView), Unterstreichungen der Beschriftung nutzen `TextStyle.Underline`, Kennzeichen/Wert der
    Elektro-Symbole sind Eingabeaktionen.
  - In PowerPoint am 20.11.2026 geprüft: gezeichnete Spitzen, Unterstreichung, Eingabedialog, abhängiges Neuzeichnen von
    Wänden mit einem Rückgängig-Schritt.
- Web-Installer (aus Slidemax übernommen, seit 20.11.2026 zweisprachig): PowerPoint unter Windows hat das
  paketierte Add-in bei deaktiviertem COM-Add-in geladen. Offen sind der Installationsablauf aus Anwendersicht
  sowie PowerPoint für Mac und PowerPoint im Browser.
- UX-Rückmeldungen des Maintainers (20.11.2026), erst COM, dann Web:
  - Erledigt am 20.11.2026 (COM, wo in der Host-Doku vermerkt in PowerPoint geprüft): Schwarz-Weiß als umkehrbare Dokumenteinstellung (Füllungen, Text, Markierungen); Menüband-Reihenfolge
    (Beschriftung = Beschriftung + Abbildungen + Grundformen direkt nach Werkzeuge, kleiner Info-Button); transparente
    Menüband-Vorschaubilder für dunkles Office; Seitenleisten-Vorschau entfernt auf der Folie gelöschte Einheiten;
    Text bearbeiten per Doppelklick und Leistenknopf; Ansichtswechsel behält Proportionen; Größe ändern um die Mitte bei
    zentrierten Teilen; Kreismenü „Einfügen ▸“ mit passenden Elementen zur Auswahl (Welle → Zahnräder und Lager,
    Leitung → Schaltzeichen, immer Beschriftung/Pfeile/Bezugszeichen), am Mauszeiger mit Fangen platziert; Schalter
    „Verankern“ neben „Einrasten“: angebundene Linienenden folgen verschobenen Einheiten, auch einheitenübergreifend.
  - Skalieren von Schemadarstellungen: erledigt (20.11.2026). Nabensymbole der Zahnräder behalten ihre Größe;
    Gelenke in Mechanismen sind bereits auf 1,4 mm begrenzt; Einzelsymbole (Gelenke, Lager, Schaltzeichen) skalieren
    bewusst als Ganzes.
  - Web-Host: dieselbe UX am 20.11.2026 erledigt (Kreismenü-Layout, Text bearbeiten, Einfügen ▸ über `suggestions`,
    Schwarz-Weiß über `setMonochrome`, Skalieren um die Mitte). Typ ▸ für Linientypen (Registry.Convert, Engine
    conversions/convert) und ausgeblendete Module in der Seitenleisten-Bibliothek ebenfalls erledigt. Beschriftung ▸ im Web-Kreismenü und die Einstellung Verankern erledigt 2026-11-20.
  - Menüband-Gruppen wie Slidemax: Struktur, Farbe, Text, Layout: am 20.11.2026 erledigt (native Formatierung wird ins Modell übernommen).
  - Werkzeuge-Menü wie Slidemax (Extras: Symbol, Dezimaltrennzeichen, Korrektursprache, Folien senden/speichern) und
    Ausblenden von Modulen im Menüband und in der Seitenleisten-Bibliothek: am 20.11.2026 erledigt.
  - Rahmenauswahl einzelner Punkte (Alt + Ziehen neben einer ausgewählten Linie): am 20.11.2026 in COM erledigt.
  - Mehr Bearbeitungseinträge in der schwebenden Leiste (Text, wichtige Parameter), dabei kurz halten: am 20.11.2026 im COM-Add-in erledigt.
- UX-Runde 21.11.2026 (Maintainer): Schnell-Anfügen-Pfeile und Ziehen aus Anschlüssen für Diagramme mit Palette
  „nächstes Element“ (`Flow`), mehr vom Kreismenü sichtbar in der schwebenden Leiste (wichtige Aktionen, Einfügen-Palette),
  Menüband-Gruppe Beschriftung in zwei Spalten, mechanische Kopplung (`Coupling`: Zahnräder bleiben im Eingriff, wenn sich
  Achsabstand oder ein Rad ändert, Wellen tragen ihre Räder) – in Core, Engine und COM erledigt. Als Nächstes: Kopplung für
  Seiten-/Schemaansichten von Zahnrädern (Teilkreislinien), Riemen und Ketten, Antriebsstränge und Räder; Schnell-Anfügen,
  Kopplung und freies Bearbeiten mit Alt auf der Web-Bühne am 21.11.2026 erledigt (Ziehen aus Anschlüssen und Verbinden
  mit Anschlüssen noch nur im COM-Add-in).
- UX-Runde 21.11.2026, Teil 2 (Maintainer), COM: Schloss-Marker an jeder Stelle, an der die Auswahl ein anderes Element
  berührt und ihm folgt, ein Klick löst oder koppelt (`Links`, `SketchObject.Released`); die Einfüge-Palette setzt passende
  Teile sofort richtig (`Fitting.Place`: Rad/Lager auf die Welle, Rad in Eingriff, Welle durch die Nabe, Lager neben ein
  Rad); „+“-Griffe für Ecken und Abzweige an Leitungen, Rohren, Straßen und Polylinien mit Verbindungspunkt am Abzweig
  (`Polylines`), Doppelklick entfernt eine Ecke. Offen: dasselbe auf der Web-Bühne (Engine-Methoden für Links, Fitting und
  Polylines); alle drei mit dem Maintainer in PowerPoint prüfen. Kartenstraßen bilden dort, wo sie sich kreuzen, bereits
  Kreuzungen.
- COM-Feinschliff 21.11.2026 (Maintainer: „bringe COM-Add-in auf Stand“): Die Leiste verdeckt keine anderen Elemente mehr,
  bis zu drei passende Teile direkt in der Leiste, innere Ecken docken nicht an, Antriebe nehmen ihre Welle mit, Riemen
  und Ketten folgen ihren Scheiben, Piktogramme für Formen, Füllungen, Leitungsführung, Wandarten und Fluid-Leitungsarten.
  Weitere Exporte für COM stehen aus.
- Für jeden Office.js-Metadatenspeicher das Kopieren und Einfügen einzelner Formen mit erneutem Öffnen unter
  Windows, auf dem Mac und im Browser prüfen (ADR-0006). Unter Windows sind duplizierte Folien, segmentierte
  Dokumenteigenschaften und die Wiederherstellung aus einer älteren PPTX geprüft.
- Den (Vektor-)PDF-Writer für den Export auf Engine-Seite festlegen.
