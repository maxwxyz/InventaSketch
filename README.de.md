<img src="assets/branding/logo-256.png" width="96" alt="InventaSketch-Logo" align="right" />

# InventaSketch

> Deutsche Übersetzung. Maßgeblich ist die englische Fassung: [README.md](README.md).

**Schnelle technische Skizzen, schematische Maschinenelemente und Zeichnungen im Schwarzweiß-Strichstil – direkt in PowerPoint und LibreOffice.**

[English](README.md) · [Spezifikation](docs/de/product/specification.md) · [Architektur](docs/de/architecture/overview.md) · [Roadmap](docs/de/ROADMAP.md) · [Benutzerhandbuch](docs/de/user-guide/README.md)

> **Entwicklungsversion 0.1.** Alle drei Hosts nutzen dieselbe Zeichen-Engine. Für die Windows-Desktop-Erweiterungen gibt es Prüfungen in den echten Anwendungen. Die [Roadmap](docs/de/ROADMAP.md) und die [Host-Fähigkeitsmatrix](docs/de/hosts/capability-matrix.md) führen die offenen Abnahmen auf.

InventaSketch ist ein Werkzeug für schnelles, pragmatisches Prototyping („quick and dirty“) für Ingenieure, Erfinder und
Fachleute für gewerblichen Rechtsschutz. Ziehen Sie ein Zahnrad, eine Welle, ein Wälzlager, einen Pfeil oder einen
Flussdiagramm-Schritt auf die Folie, skalieren Sie es frei, lassen Sie es an seinen Nachbarn einrasten und ergänzen Sie
Bezugslinien und Bezugszeichen – ohne Maße, ohne Modul, ohne Zähnezahl. Wenn Sie mehr brauchen, tragen dieselben Objekte
optionale technische Parameter, lassen sich gegen die Zeichnungsvorschriften der Ämter (DPMA, EPA, PCT, USPTO) prüfen
und monochrom exportieren.

## Highlights (Zielumfang)

- **Getriebe in Sekunden:** Stirnräder, Hohlräder, Kegelräder, Schnecke/Schneckenrad, Planetensätze und Differenziale;
  Wellen und Wälzlager im Getriebeschema (Strichdarstellung nach den Konventionen von VDI 2127 / ISO 3952), vereinfachte
  Darstellung (im Stil von ISO 2203) und Schnitte – das Einrasten lässt Zahnräder auf ihren Teilkreisen kämmen und setzt
  Naben auf Wellenachsen.
- **Technische Abbildungen:** Bezugszeichen mit geraden oder gekrümmten Bezugslinien, konsistente Nummerierung über alle
  Figuren, Schraffur, FIG-Beschriftungen, Blattnummern, Amtsprofile (DPMA, EPA, PCT, USPTO) mit quellenbelegter
  Vorabprüfung (Preflight) und Schwarz-Weiß-Export.
- **Beschriftungswerkzeuge:** Pfeile mit vielen Pfeilspitzen, gekrümmte und gewinkelte Verbinder, Bemaßungen, Klammern,
  Schnitt- und Bruchlinien, Textfelder, Legenden, Symbole der Technischen Mechanik, Flussdiagramm-Formen.
- **Native Objekte zuerst:** Eingefügte Figuren sind native, bearbeitbare PowerPoint-/LibreOffice-Formen, wo immer der
  Host dies zulässt; Export als SVG/PDF/PNG.
- **Modulare Fachgebiete (verfügbar):** Mechanik und Getriebe (auch Gewindetriebe, Freiläufe, Wandler, CVT,
  Wellgetriebe, Zykloidgetriebe, Gehäuse), Kinematik (Gelenke, Koppelgetriebe, Kurven, Bewegung),
  Elektrotechnik (Schaltzeichen, Leitungen, Hausinstallation, Leistungselektronik, illustrative Leiterplatte),
  elektrische Maschinen (Radial- und Axialfluss, Komponenten, Antriebsblöcke), Automotive/ADAS/HMI (Fahrzeuge,
  Personen, Straßen, Sensoren, Anzeigen), Architektur und Grundrisse (Wände, Öffnungen, Räume, Treppen, Möbel),
  Diagramme (UML, ER, Sequenz, Aktivität, System, BPMN), Karten und Routen, Fluidtechnik, Abbildungen für Anmeldungen,
  technische Gebäudeausrüstung (Heizung, Sanitär, Lüftung, Elektro-Ergänzungen mit Grundriss, Schnitt und Schema
  derselben Installation), Diagramme und
  Kennlinien (XY, Balken, Drehmoment-Drehzahl, Wirkungsgradkennfeld, Pumpenkennlinie, Bode-Diagramm, Toleranzbänder),
  Verfahrens- und Wärmetechnik (R&I-Apparate, Armaturen, PLT-Stellen, Lüftungsbauteile, T-s-, p-v- und p-h-Kreisprozesse),
  Energiesysteme (PV, Wind, Speicher, Elektromobilität, Wasserstoff, Wärmepumpen, Netzanschluss und Einlinienschaltbilder
  über alle Spannungsebenen) und Robotik (Knickarm-, SCARA-, Delta-, Portal- und mobile Roboter, gestellt über ihre
  Gelenkwinkel, Greifer und Werkzeuge, Arbeitsräume, Arbeitszellen und Sicherheitstechnik), Optik (Linsen, Spiegel,
  Prismen, Gitter, Quellen und Detektoren mit live verfolgten Strahlen und konstruiertem Bild) sowie Verteiler und
  Installation (Reiheneinbaugeräte, Reihenklemmen, Kabel; Exporte von Installationsliste, Stromkreisplan,
  Verteilerbelegung, Klemmenplan und Kabelliste).
- **Technische Werte (optional):** wo Elemente Werte tragen (Elektro, Maschinenelemente und Antriebe, Fluidtechnik,
  Verfahrenstechnik, Gebäudetechnik, Energie), werden die übrigen live mit Einheiten, Toleranzbereichen, der Formel
  Schritt für Schritt und ihrer Quelle berechnet, mit Plausibilitätsprüfungen und Rechenblatt; ein Rechner mit Einheiten
  ist eingebaut.
- **Aufgeräumte Oberfläche:** helles/dunkles/automatisches Design, Deutsch/Englisch (automatisch), schwebende
  Kontextleiste, Kreismenü per Rechtsklick, interaktiver Seitenleisten-Editor dort, wo der Host keine Interaktion auf
  der Folie erlaubt.

## Hosts

| Host | Plattformen | Status |
|---|---|---|
| PowerPoint-COM-Add-in | Windows | Native Formen und Bearbeitung auf der Folie in PowerPoint geprüft. Bei gleichzeitiger Registrierung beider Add-ins war ein Reiter mit den nativen COM-Gruppen sichtbar. |
| PowerPoint-Web-Add-in (Office.js, interaktiver Seitenleisten-Editor) | Windows, macOS, Web | WebAssembly-Engine und Editor implementiert. Die Abnahme in PowerPoint im Web und auf dem Mac steht aus. |
| LibreOffice-Erweiterung (Impress, Draw, Calc) | Windows, macOS, Linux | Python-UNO-Erweiterung mit nativen Formen und Seitenleiste unter Windows geprüft. Die Hosttests unter Linux und macOS stehen aus. |

## Build

Voraussetzungen: .NET 10 SDK (das Build-Skript installiert es bei Bedarf benutzerlokal); Node.js 20+ für das Web-Add-in.

```powershell
.\scripts\build.ps1
```

```bash
./scripts/build.sh
```

Bei Pushes und Pull Requests läuft der macOS-Build auf Apple Silicon. Meldet GitHub, dass kein ARM-Runner verfügbar war, lässt sich unter **Actions → build → Run workflow** mit `macos-26-intel` derselbe Build einschließlich Tests auf einem Intel-Mac starten.

## Aufbau des Repositorys

```text
src/InventaSketch.Core            Engine-Kern (Modell, Geometrie, Einrasten, Rendering, Persistenz)
src/InventaSketch.Modules.*       Fachmodule (Annotation, Figures, Mechanical, …)
src/InventaSketch.Engine          JSON-Engine-API, gemeinsam für alle Hosts
hosts/office-web                  PowerPoint-Web-Add-in (WebAssembly-Engine + TypeScript-UI)
hosts/powerpoint-com              PowerPoint-COM-Add-in (.NET Framework 4.8)
hosts/libreoffice                 Python-UNO-Erweiterung und .NET-Engine-Prozess
tests                             xUnit-Tests; tests/powerpoint-com: PowerPoint-UI-Szenarien
docs/en, docs/de                  Dokumentation (Englisch maßgeblich, deutsche Übersetzung)
docs/adr                          Architekturentscheidungen (ADRs)
```

## Mitwirken

Siehe [CONTRIBUTING.md](CONTRIBUTING.md) und [CLAUDE.md](CLAUDE.md) (Arbeitsregeln für Menschen und KI-Agenten, beide
auf Englisch).

## Lizenz

[Apache License 2.0](LICENSE). Die Angaben zu den Zeichnungsvorschriften der Ämter dienen nur als Hilfestellung und
sind keine Rechtsberatung.
