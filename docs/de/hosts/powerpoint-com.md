# PowerPoint-COM-Add-in (Windows)

> English (maßgeblich): [../../en/hosts/powerpoint-com.md](../../en/hosts/powerpoint-com.md)

## Architektur

- `hosts/powerpoint-com/InventaSketch.AddIn` – .NET-Framework-4.8-Klassenbibliothek, AnyCPU, COM-sichtbare
  Einstiegsklasse `InventaSketch.AddIn.Connect` (`IDTExtensibility2`, `IRibbonExtensibility`). Die Office-Interop-Typen
  kommen aus NuGet und werden eingebettet; das Projekt baut mit `dotnet build`, es werden keine Interop-Assemblies
  ausgeliefert.
- Die Engine (`InventaSketch.Engine` + Module, netstandard2.0) läuft im Prozess. Bibliothekselemente werden von der
  Engine erzeugt, von `DrawPlanBuilder` mit `DrawCapabilities.Full` heruntergebrochen und von `ComRenderer` als native
  Formen geschrieben: `AddShape` (Rechteck, abgerundetes Rechteck, Ellipse, Dreieck, Raute), `AddLine` mit
  Strichmustern und nativen Pfeilspitzen, `BuildFreeform` für Polylinien und Bézierpfade, `AddTextbox`, Gruppierung über
  `Shapes.Range(...).Group()`.
- Jede eingefügte Einheit ist eine Gruppe (oder Einzelform) namens `ISK:<typ>:<id>` mit den Tags `ISK_ID`, `ISK_TYPE`
  und `ISK_MODEL` (komprimiertes Modell, ADR-0006). Ein Rückgängig-Schritt pro Einfügen (`StartNewUndoEntry`).
- Austausch mit LibreOffice (`OnSlide/DocumentMirror`): Vor dem Speichern wird das Modell jeder Einheit in die
  benutzerdefinierten Dokumenteigenschaften `ISK_MODEL_<id>` gespiegelt (Teilstücke mit bis zu 255 Zeichen, Suffixe `_1`, `_2` …),
  die gezeichneten Grenzen in `ISK_BOUNDS_<id>` (LibreOffice-Format, Punkt); Spiegel gelöschter Einheiten werden
  entfernt. Nach dem Öffnen erhalten Formen namens `ISK:<typ>:<id>` ohne Tags, aber mit gespiegeltem Modell (von
  LibreOffice gezeichnet) ihre Tags zurück und sind wieder Einheiten; der Gespeichert-Status bleibt erhalten. Am
  2026-11-20 in beide Richtungen mit PowerPoint 16 und LibreOffice 26.8 (.pptx) verifiziert.
- Menüband-Register **InventaSketch**, aus der Modulbibliothek erzeugt: eine Werkzeuggruppe (Editor, Fangen und
  Kontextleiste – gespeichert in `%LOCALAPPDATA%\InventaSketch\settings.json` –, Schwarzweiß, Info), danach eine Gruppe
  je Modul mit einer Vorschau-Galerie je Bibliothekskategorie (6 Spalten, Name im Tooltip; Gruppen mit vielen
  Kategorien zeigen nur Symbole, damit das Register auf Laptop-Bildschirme passt). Neue Module erscheinen ohne
  Änderung am Menüband. Vorschaubilder werden mit GDI+ aus den Engine-Primitiven gerendert und folgen dem Office-Design.
- Schwebende Leiste und Kreismenü zeigen abstrakte Linien-Piktogramme (`IconIds`, gezeichnet von
  `OnSlide/IconPainter`) für Ansichten, Spiegeln, Drehen, Duplizieren, Löschen, Typ- und Beschriftungsmenü – bewusst
  keine Abbildung des konkreten Elements; die Leiste zeigt einen Tooltip für die Schaltfläche unter dem Mauszeiger.
  Rendertests (`tests/InventaSketch.AddIn.Tests`, Windows) schreiben helle und dunkle PNGs von Leiste und Kreismenü zur
  Sichtprüfung. Die Sprache folgt der Office-Oberflächensprache (Deutsch bei deutscher LCID, sonst Englisch).
- Automatisierungsobjekt für Skripte und Tests: `Application.COMAddIns("InventaSketch.AddIn.Connect").Object` mit
  `Insert(itemId)`, `Place(itemId)`, `Editor(visible)`, `Command(commandId)`, `LibraryItems()`, `Version()`.
  `Command` führt einen Leisten- oder Kreismenü-Befehl auf der ausgewählten Einheit aus (`dup`, `rot90`, `view:<id>`,
  `act:<aktion>`, `anim`).
- **Als Folien animieren** (Kreismenü von Mechanismen, `ObjectType.AnimationFrames`): Die Folie wird 11-mal dupliziert,
  jede Kopie zeigt die Einheit beim nächsten Antriebswinkel (gleicher Name, gleiche Stapelposition) und erhält einen
  Morph-Übergang (`ppEffectMorphByObject` = 3954, aus der installierten Typbibliothek gelesen), der nach 0,4 s
  weiterschaltet. Ein Rückgängig-Schritt. Am 2026-11-20 mit einem Viergelenkgetriebe verifiziert.
- Protokoll: `%LOCALAPPDATA%\InventaSketch\addin.log`.
- Logo: `assets/branding/logo.svg` ist die einzige Quelle; `hosts/office-web/scripts/icons.mjs` rastert daraus die
  Manifest-PNGs und `assets/branding/inventasketch.ico` (16–256 px). Die .ico ist im Add-in eingebettet (`Branding`) und
  erscheint in den Titelleisten von Eingabe- und Info-Dialog, auf der Info-Schaltfläche und der eingeklappten
  Werkzeuggruppe im Menüband sowie als Programmsymbol des Web-Hosts.

## Bearbeiten und Weitergeben von Präsentationen

- Die Seitenleiste und verzögerte Platzierungs- oder Bearbeitungsbefehle gehören zum ursprünglichen PowerPoint-Fenster
  und zur ursprünglichen Folie. Ein Fenster- oder Folienwechsel verwirft veraltete Eingaben. Ein Befund der
  Kompatibilitätsprüfung führt auch nach dem Umsortieren von Folien zur ursprünglichen Form.
- Bei beschädigten Formdaten kann das Add-in die gespeicherte Modellkopie wiederherstellen, wenn sie zur Zeichnung passt.
  Durch Kopieren in PowerPoint können interne Kennungen mehrfach vorkommen. Die Patentprüfung zeigt jede physische Kopie.
  Vor Änderungen an den Bezugszeichen verlangt die Nummerierung, mehrdeutige Kennungen aufzulösen.
- Beim Ersetzen einer Zeichnung bleiben die bisherigen Formen erhalten, bis die neuen Formen vollständig gezeichnet sind.
  Linientransparenz und objektbezogene Formatierungen bleiben beim Gruppieren erhalten. Beim Wechsel des Dezimaltrennzeichens
  behält der umgebende Text seine Zeichenformatierung.
- Der PPTX-Export ausgewählter Folien übernimmt deren Modelle einschließlich älterer Web-Zeichnungen. Eingebettete
  Modelldaten ausgeschlossener Folien werden aus der exportierten Datei entfernt.
  Haben zwei unabhängig bearbeitete Kopien dieselbe Modellkennung und liegen beide in manuellen PowerPoint-Gruppen,
  nennt der Export die betroffene Zeichnung. Die Gruppierung dieser Kopien aufheben und die Präsentation einmal
  speichern, damit jede Kopie einen eigenen Modelleintrag erhält.
- „Folien bereinigen“ prüft den gewählten Bereich vor der ersten Modelländerung. Bei einer manuell gruppierten
  Zeichnung oder einem unlesbaren Modell nennt der Bericht Folie und Form, damit der Benutzer die Ursache beheben kann.

## Interaktion auf der Folie

`OnSlide/OnSlideController` ergänzt Interaktion direkt auf der Folie nach in Slidemax bewährten Mustern:

- **Abbildung:** `SlideView` tastet `DocumentWindow.PointsToScreenPixelsX/Y` über eine große Spanne ab (die API rundet)
  und findet den Folienbereich unter der Folienmitte. Alles läuft Monitor-DPI-bewusst (`DpiScope`).
- **Eingabe:** threadlokale `WH_MOUSE`/`WH_KEYBOARD`-Hooks auf dem UI-Thread von PowerPoint, nur aktiv, solange ein
  Modus läuft oder eine InventaSketch-Einheit ausgewählt ist. Hooks rechnen und zeichnen nur; Objektmodellaufrufe laufen
  über `BeginInvoke`. Drücken/Loslassen-Paare werden nie zwischen PowerPoint und Add-in aufgeteilt.
- **Overlay:** ein durchklickbares Layered Window über dem Folienbereich (`UpdateLayeredWindow`, Alpha je Pixel).
- **Sofort einfügen (26.11.2026):** Ein Element aus einer Menüband-Galerie, der Seitenleiste, dem Einfügefeld (Kreismenü,
  Strg+Leertaste) oder an einem Bau-„+“ wird sofort eingefügt und ausgewählt; nichts hängt am Mauszeiger, die Galerie
  schließt sich. Ohne Auswahl landet es in der Mitte der sichtbaren Folie, mit Auswahl daneben (auf der Seite, auf der
  das Kreismenü geöffnet wurde); passende Teile werden weiterhin dort platziert, wo sie passen (Zahnrad auf der Welle,
  Lager neben dem Zahnrad). Beim anschließenden Ziehen rastet es wie gewohnt ein. Das Einfügen am Mauszeiger (Umriss
  folgt dem Zeiger, Klick platziert) bleibt nur für Automatisierung und UI-Tests.
- **Menüband-Menüs:** Elektroinstallation und Verteiler teilen sich das Menü der Elektrotechnik und Elektronik
  („Elektro & Installation“).
- **Ziehen mit Fangen:** Drücken innerhalb einer ausgewählten Einheit verschiebt sie mit demselben Fangen und roten
  Hilfslinien; ein Rückgängig-Schritt beim Loslassen.
- **Größe ändern mit Fangen:** die Größengriffe von PowerPoint werden übernommen. Eckgriffe skalieren gleichmäßig
  (`Umschalt`: frei), Kantengriffe strecken eine Achse, `Strg` skaliert um die Mitte, `Alt` schaltet das Fangen ab.
  Bei gleichmäßiger Skalierung rastet der Teilkreis eines Zahnrads in den Eingriff mit einem Nachbarrad oder Hohlrad
  ein. Die Vorschau zeigt den Faktor; beim Loslassen wird die Einheit aus ihrem Modell neu gezeichnet (Parameter
  unverändert, nur Größen).
- **Drehen mit Fangen:** der Drehgriff wird übernommen; Fangen auf Vielfache von 15° innerhalb 4° (`Umschalt`: strikt
  15°, `Alt`: frei).
- **Tastatur (Einheit ausgewählt, Folie im Fokus):** `R` 90° drehen (`Umschalt+R` zurück), `X` / `Y` horizontal /
  vertikal spiegeln, `Strg+D` duplizieren mit neuen IDs, `Umschalt+F10` oder Kontextmenütaste öffnen das Kreismenü,
  Strg+Doppelklick wählt, was mit dem Element verbunden ist (unten).
  Pfeiltasten, `Entf`, `Strg+C/X/V` bleiben bei PowerPoint; eine eingefügte Kopie erhält bei Auswahl automatisch neue
  IDs.
- **Design:** Leiste und Kreismenü folgen dem Office-Design (Dunkelgrau/Schwarz oder „Systemeinstellung“ bei dunklem
  Windows-App-Design → dunkel).
- **Zweipunkt-Werkzeug:** Linien, Pfeile, Bemaßungen und Bezugslinien werden wie Verbinder gesetzt: am Startpunkt
  drücken und zum Endpunkt ziehen (oder Start klicken, Ende klicken). Beide Enden rasten an Mittelpunkten, Ecken, Enden
  und Ports anderer Einheiten ein.
- **Punkte bearbeiten:** eine ausgewählte Linie/Pfeil/Bemaßung/Bezugslinie zeigt Rautengriffe auf ihren Punkten;
  Ziehen verschiebt sie mit magnetischem Fangen (`Alt`: frei).
- **Typ umwandeln und Beschriftung steuern (Kreismenü):** „Typ ▸“ (Linie, Pfeil, Doppelpfeil, gebogener Pfeil,
  Winkelverbinder, Bezugslinie, Bezugszeichen, lineare und schräge Bemaßung; Endpunkte, Zeichen/Text, Ebene, Gruppe und
  Farbe bleiben erhalten) und „Beschriftung ▸“ aus den optionalen Parametern des Typs.
- **Griffe auf der Folie (schrittweise Anzeige, 25.11.2026):** das Konzept steht in
  [docs/de/design/interaction-ux.md](../design/interaction-ux.md). Nach einer Auswahl bleibt die Folie ruhig:
  PowerPoints Rahmen, die orangen Punktrauten einer Linie und höchstens **ein** blaues „+“ an der nützlichsten Stelle
  zum Weiterbauen. Das ist das freie Ende einer Linie oder Leitung, die freie Seite eines Zahnrads, ein freies
  Achsende oder ein Anschluss, die Unterseite einer Tabelle oder das Dreieck unter einem Diagrammknoten. Alle anderen
  Griffe blenden sich ein, wenn der Mauszeiger auf etwa 40 logische px herankommt, und wieder aus; Umschalt zeigt alle.
  Das sind weitere „+“, Eckpunkte, Abzweig- und Knotenpunkt-Griffe, Schlösser, Wertgriffe und die übrigen Dreiecke. Wo
  das Element an einem anderen hängt, markiert ein winziger grauer Punkt die Stelle; in der Nähe erscheint das Schloss
  (grau), unter dem Zeiger wird es blau und zeigt seine Zuleitung. Alle Griffe werden gemeinsam angeordnet
  (`HandleLayout`): nie übereinander oder auf PowerPoints Griffen, 24 px Trefferflächen, der nächste gewinnt.
- **Zwischen Tabellenzeilen und -spalten einfügen:** eine Tabelle zeigt außerdem kleine „+“-Punkte am linken Rand an jeder
  inneren Zeilenlinie und am oberen Rand an jeder inneren Spaltenlinie (sie erscheinen nahe am Zeiger); ein Klick fügt
  genau dort eine leere Zeile oder Spalte ein. Die Stellen kommen aus der Engine (`IInsertHandles`, Core) und erscheinen
  nie in der Leiste oder im Kreismenü.
- **Schwebende Leiste:** für jedes Element gleich aufgebaut, höchstens vier Knöpfe plus „⋯“:
  1. Die Hauptaktion mit kurzem Text. Je nach Element ist das „Ändern in …“ nach Schnell-Anfügen, „Daten“
     (Diagramme), „Text“ (Texte, Diagrammknoten, Tabellen: die Zellen), „Ansicht“ (Elemente mit mehreren Ansichten,
     eine Auswahlliste) oder die erste Stil-Auswahl (Linien).
  2. Bis zu drei Piktogramme mit Tooltips: eindeutige eigene Aktionen des Elements, Ansicht, Einfügen, Skizzieren,
     Koppelkurve, Zerlegen, Bewegen, Baugruppe wählen, Stil-Auswahlen, 90° drehen/Spiegeln, wo es etwas ändert.
  3. „⋯“: das Kreismenü mit allem, gruppiert.

  Eine gewählte Ecke zeigt „Teilen“ und „Entfernen“. Ein gewähltes Diagrammteil zeigt seinen Namen, seine drei
  häufigsten Befehle und „⋯“. Knöpfe sind 32 logische px groß mit deutlichem Hover. Die Leiste steht über der
  Auswahl, abseits des Drehgriffs; verdeckt sie dort andere Elemente (ein gekoppeltes Zahnrad, die Welle), wandert sie
  nach unten, rechts oder links, wo sie am wenigsten verdeckt (`FloatingBar.Placement`). Innerhalb von 12 logischen px
  ist sie voll deckend, sonst 0,92 und über 180 px ausblendend; unter 0,1 ist sie bis zur nächsten Auswahl verborgen.
  Tippen blendet sie aus. Klicks auf die Leiste erreichen nie die Folie. Jeder Befehl bleibt im Kreismenü erreichbar
  (UI-Tests: `CommandIds`, Protokollzeile „Commands: …“).
- **Auswahlen als Dropdowns:** eine Auswahl in der Leiste (Linientyp, Pfeilspitzen, Linienart, Führung, Ansicht …)
  zeigt ihren aktuellen Wert als Piktogramm (`ParamOption.Icon`, `ParamDef.WithOptionIcons`) oder kurzen Text mit
  kleinem Pfeil. Ein Klick öffnet darunter eine Liste mit Piktogramm und Beschriftung jeder Option, die aktuelle
  markiert; ein Klick auf eine Zeile wählt, ein Klick daneben schließt. Im Kreismenü ist jede Auswahl ein Eintrag unter
  „Stil ▸“ mit denselben Optionen. Durchschalt-Aktionen über dieselben Parameter (`ContextAction.ParamKeys`) erscheinen
  nicht doppelt.
- **Planmaßstab auf der Folie:** Planelemente (`ObjectType.UsesPlanScale`: Wände, Räume, Öffnungen) haben
  „Planmaßstab …“ im Kreismenü (Ansicht ▸); es öffnet die Eingabe und zeichnet die Folie neu.
- **Einheiten des Web-Add-ins:** vom Web-Add-in aufgeteilte Modell-Tags (`ISK_MODEL`, `ISK_MODEL_2` …, `ISK_MODEL_N`)
  werden beim Lesen zusammengesetzt (`SketchUnits.ModelTag`).
- **Schnell-Anfügen (Diagramme):** Ablaufdiagramm-, UML-, ER-, BPMN-, System- und Grundform-Elemente
  (`ObjectType.ChainConnector`) zeigen das blaue Dreieck unten; die Dreiecke der anderen Seiten und die Anschlusspunkte
  erscheinen, wenn der Mauszeiger nahe kommt. Klick auf ein Dreieck: Eine Kopie entsteht auf dieser Seite (hinter schon
  vorhandenen Elementen) mit dem passenden Verbinder zwischen den zugewandten Anschlüssen, an beiden Enden angehängt
  (`Flow.QuickAdd`); die Leiste bietet dann „Ändern in …“, ein Klick macht aus der Kopie ein anderes Element, der
  Verbinder bleibt (`Flow.Replace`). Dreieck oder Anschluss ziehen: auf einem Anschluss eines anderen Elements
  loslassen verbindet beide, auf freier Fläche entsteht dort ein neues Element. Je ein Rückgängig-Schritt.
- **Passende Teile einfügen:** „Einfügen …“ (Leiste, Kreismenü, Strg+Leertaste) nennt passende Teile zuerst. Ein
  gewähltes Teil kommt dorthin, wo es passt: die ausgewählte Einheit wird Objekt für Objekt geprüft, Wellen zuerst, dann
  die Welle, auf der ein gewähltes Zahnrad sitzt. Findet sich kein Platz, folgt das Teil dem Mauszeiger, und nahe einer
  Welle zeigt die Vorschau es schon eingepasst (ein Kugellager auf der Welle, in deren Ansicht und Größe, „Passt hier –
  Klick fügt ein“). Der Klick fügt genau das ein; Alt setzt frei. Das Einfügefeld schließt mit Esc oder einem Klick
  daneben.
- **Kreismenü:** Rechtsklick auf eine ausgewählte Einheit, Umschalt+F10 oder „⋯“. Es hat acht feste Plätze für jedes
  Element, im Uhrzeigersinn ab oben:
  - Text …
  - Bearbeiten ▸ (die eigenen Befehle des Elements)
  - Einfügen …
  - Duplizieren
  - Stil ▸ (jede Auswahl mit ihren Optionen)
  - Löschen
  - Ansicht ▸ (Ansichten, Planmaßstab)
  - Anordnen ▸ (drehen, spiegeln, „Verbundene auswählen ▸“, als Folien animieren)

  Die Mitte nennt das Element (oder das offene Untermenü). Plätze ohne Inhalt für dieses Element bleiben mit wenig
  Kontrast ausgegraut, und ein Klick darauf lässt das Menü offen. Untermenüs beginnen mit „← Zurück“; lange gehen in
  „Mehr ▸“ weiter. Der Eintrag unter dem Zeiger zeigt einen Hinweis in einer Zeile unter dem Ring. Esc oder ein Klick
  daneben schließt das Menü.

- **Auswahldarstellung und „Verbundene auswählen“ (25.11.2026):** Regeln in
  [docs/de/design/interaction-ux.md](../design/interaction-ux.md#6a-auswahldarstellung-und-verbundene-auswählen-25112026).
  - Jede InventaSketch-Auswahl (ein Element, mehrere, das Ergebnis von „Verbundene auswählen“) zeigt einen weichen blauen
    Schein entlang der genauen Kontur ihrer Elemente, auf dem Overlay unter den Griffen gezeichnet
    (`OnSlide/SelectionHalo.cs`). Ihre eigenen Linien und das Innere ihrer geschlossenen Formen bleiben frei; über einem
    darüberliegenden Element zeigt sich der Schein trotzdem, so ist klar, welches von übereinanderliegenden Elementen
    gewählt ist. Helle Folien bekommen ein kräftigeres Blau, dunkle (Hintergrund von der Folie oder ihrem Master) ein
    helleres.
  - Der Schein wird je Auswahl, Vorschau und Ansicht einmal gezeichnet (verbreiterte Grundelemente, eine weichgezeichnete
    Maske in halber Auflösung) und zwischengespeichert; in den Maus- und Tastatur-Hooks wird er nur aus dem Speicher
    gezeichnet. Beim Ziehen, Skalieren und Drehen ist er ausgeblendet, ebenso solange PowerPoint eine Mehrfachauswahl
    verschiebt.
  - Kreismenü, Anordnen ▸ „Verbundene auswählen ▸“: die Arten, die für das Element zutreffen (`Connectivity.Options` auf
    einem Kontextdokument mit allen Einheiten der Folie): Netz, Bewegt sich mit, Folgende Elemente, Geschlossene
    Schleife, Raumwände. Überfahren eines Eintrags lässt die Elemente, die er dazunähme, schwächer leuchten; Wählen wählt
    ihre Formen aus. „Baugruppe wählen“ in der Leiste ist „Bewegt sich mit“ (beim Überfahren dieselbe Vorschau).
  - Strg+Doppelklick auf das gewählte Element wählt die sinnvollste Art (`Connectivity.AutoKind`). Strg+A bleibt bei
    PowerPoint („Alles auswählen“).
  - Befehls-IDs `connect:net|coupled|chain|loop|walls` (Automation `Command`; `assembly` = `connect:coupled`);
    Protokollzeilen „Halo: selected=…; connected=…“ und „Select connected (Art): n units: …“; UI-Szenario
    `select-connected`.

- **Farbe nach Medium und Namen über Folien hinweg (26.11.2026):** Regeln in
  [docs/de/design/interaction-ux.md](../design/interaction-ux.md#6b-farbe-nach-medium-und-zusammengehörige-namen-26112026).
  - Mehr ▸ „Farbe nach Medium“ ▸ Aus (eigene Farben) / Nach Medium: Teil des Folienstils (`colors=medium` in `ISK_STYLE`),
    jede Einheit der Folie wird in einem Rückgängig-Schritt neu gezeichnet, neue Einheiten übernehmen ihn
    (`Connect.ApplyColorBy`). Die Farben setzt die Engine beim Zeichnen (`LineMedia`), daher stellt Ausschalten das
    ursprüngliche Aussehen wieder her; Schaltschrankadern behalten ihre echte Farbe. „Legende einfügen“ im selben Menü fügt
    die auf der Folie verwendeten Farben als eine Einheit ein (Beschriftungslinien und Texte, oben rechts).
  - Leiter und Leitungsfunktion: die Auswahlliste „Leiter ▸“ (elektrische Leitungen), „Leitungsfunktion ▸“
    (Fluidleitungen) oder „Stoff (DIN 2403) ▸“ (Prozessleitungen) in Leiste und Kreismenü (`act:line.role=<Wert>`).
  - Bezeichnungen: „Bezeichnung …“ und „Wertangabe …“ (`act:line.ref`, `act:line.value`) an jeder Verbindungslinie ohne
    eigene Bezeichnung, „Endmarkierungen“ (`act:line.ref.ends`), sobald sie eine hat, „Bezeichnung …“ (`act:elem.ref`) an
    Elementen mit Anschlussports und ohne eigenes Kennzeichen. Jede Einheit speichert ihre Bezeichnungen im Form-Tag
    `ISK_REFS`; beim Zeichnen einer Einheit werden Bezeichnungen, die auf anderen Folien vorkommen, zu Fortsetzungsmarken
    „→ W3, Folie 4“ (`OnSlide/Continuations.cs`, Engine `RenderContext.Continuations`). Marken anderer Folien werden
    aktualisiert, wenn deren Einheiten neu gezeichnet werden.
  - „Verbundene auswählen ▸ Gleicher Name“ (`connect:samename`) wählt die Einheiten mit derselben Bezeichnung auf der
    Folie; das Untermenü meldet die anderen Folien („Gleicher Name: auch auf Folien 2, 4“, Eintrag `info:samename`), die
    Protokollzeile ebenso. Automation: `SetColorBy`, `InsertLegend`, `CommandWithInput(Befehl, Wert)` (eine Eingabeaktion
    ohne Abfrage), `SameNameElsewhere()` („W3=2“). UI-Szenario `medium-names`.

- **Teile eines Elements (Diagramme, Abbildungen):** der erste Klick auf eine Kurve, einen Punkt, eine Fläche, eine Achse
  oder eine Grenzlinie eines Diagramms wählt direkt dieses Teil (Gitterlinien und Teilstriche zählen weniger als Kurven).
  Das gewählte Teil leuchtet, der Rest des Elements schwach; die Leiste zeigt den Namen des Teils, seine Auswahlen als
  Klapplisten und „⋯“. Punkte einer Kurve werden einzeln gezogen oder gelöscht, eine ganze Kurve wird gezogen (ihre
  Daten wandern mit). „Kurve skizzieren“ (Stift, direkt nach „Daten“) zeichnet eine neue Reihe von Hand; gespeichert
  werden nur die Stützpunkte, die Klappliste „Detailgrad“ (gering, mittel = adaptiv, hoch) bestimmt wie viele, und die
  Zeichengeschwindigkeit wird berücksichtigt. „Kurvenform“ schaltet zwischen geglättet, interpoliert,
  Ausgleichsfunktion, geraden Abschnitten und wie gezeichnet um, ohne die Zeichnung zu verlieren.
- **Geschlossene Auswahlknöpfe:** eine geschlossene Klappliste zeigt das Piktogramm oder Bild der aktuellen Möglichkeit.
  Würde dieses Bild das des Nachbarn wiederholen (Ausgleichsfunktion, Glättung und Detailgrad einer skizzierten Kurve
  zeigen alle die aktuelle Kurve), zeigt sie das eigene Piktogramm der Auswahl (`ActionChoice.BarIcon`) oder den Namen
  der aktuellen Möglichkeit (`LabelInBar`). Bilder von Möglichkeiten sind so kräftig gezeichnet wie die Piktogramme
  daneben.
- **Werte und Rechner (Calc 2):** siehe [engineering-calculations.md](../design/engineering-calculations.md) Abschnitt 11:
  Werte-Stufe (Schnellskizze / Erkunden / Ingenieur), „Werte“ in der Leiste, Bearbeiten ▸ Werte ▸ im Kreismenü,
  Wertekarte, Werte-Beschriftung, Ziehgriffe, Konflikt-Abzeichen. Mehr ▸ „Rechner mit Einheiten …“ öffnet einen
  nicht-modalen Rechner (Ausdrücke und Umrechnungen, „Anzeigen in“, Rechenschritte, Verlauf). Calc 6: die Karte listet
  die Plausibilitätswarnungen des Elements mit Regel und Quelle und einem Link „Stummschalten“ (auch dafür erscheint das
  ⚠-Abzeichen); „Rechenblatt …“ (Karte und Menü Mehr) liefert CSV, Markdown oder LaTeX mit Kopieren, Speichern und „Als
  Tabelle einfügen“; Werte ▸ „Werte anzeigen in“ legt bevorzugte Einheiten (bar/MPa/kPa, min⁻¹/s⁻¹/rad/s, kWh/MJ/J,
  W/kW) je Präsentation fest.
- **Menü „Mehr“ (Menüband):** „Prüfen und Weitergeben“ (Prüfpunkte, Folien senden, Folien speichern, Import von
  matplotlib-, pgfplots- und TikZ-Code), dann Werkzeuge: Symbolgröße ×1/×1,5/×2 für alle Standardsymbole der Folie (neue
  Symbole übernehmen sie), Werte-Stufe, Rechner.
- **Alle Teile nummerieren ohne Auswahl** (26.11.2026, Runde 4): Mehr ▸ „Prüfen und Weitergeben“ ▸ „Alle Teile
  nummerieren ▸“ direkt unter „Kompatibilität prüfen …“ (Umnummerieren-Piktogramm). Das Untermenü wird beim Öffnen aus
  den Seitenbefehlen der Engine gebaut (`PageActions`, `SlideNumbering.cs`): „10, 20, 30 …“ und „1, 2, 3 …“ für die
  aktuelle Folie; ausgegraut mit dem Hinweis „Jedes Teil dieser Folie hat ein Bezugszeichen“, wenn nichts zu tun ist,
  nur „Auf dieser Folie gibt es keine Teile“ ohne Teile. Die Einheiten der Folie bilden eine Seite; die Bezugszeichen der
  anderen Folien zählen als belegt, neue Bezugszeichen schließen also an. Teile, die ein Bezugszeichen erhalten, werden
  in ihren Einheiten neu gezeichnet (die Stückliste folgt), jedes neue Bezugszeichen wird eine eigene Einheit (es folgt
  seinem Teil wie ein von Hand gesetztes), ein Rückgängig-Schritt. Gleiche Teile teilen sich ein Bezugszeichen.
- **Bezugszeichen über Folien hinweg** (26.11.2026, Runde 5): `SlideNumbering.OtherSlides` fasst die Bezugszeichen aller
  anderen Folien zusammen (`OtherPage.Of`: Bezugszeichen, Teilename, Teileart) und übergibt sie dem Seitenbefehl der
  Engine; ein Teil, das einem auf einer anderen Folie nummerierten gleicht (gleicher Typ, Text und Parameter, Bezeichnung
  eingeschlossen), übernimmt dessen Bezugszeichen und Namen; in die Einheiten dieser Folie kommen nur die Einträge der hier
  vergebenen Bezugszeichen. Das eigene Menü *Alle Teile nummerieren ▸* eines Bezugszeichens führt denselben Folienbefehl
  aus (`act:patent.numerals.auto=…` wird an `SlideNumbering.Run` geleitet). Die Kompatibilitätsprüfung
  (`PatentCheck.Run`) übergibt jeder Folie die Bezugszeichen der anderen (`PreflightOptions.Elsewhere`, „Folie n“): ein
  Bezugszeichen, das auf einer anderen Folie ein anderes Teil bezeichnet (`PF-REF-DUPLICATE`), und dasselbe Teil mit
  unabhängigen Bezugszeichen auf zwei Folien (`PF-REF-LABEL`) werden gemeldet. Die Prüfung übernimmt jetzt auch die
  Bezugszeichenlisten der Einheiten in das Folienmodell (vorher prüfte sie die Objekte ohne ihre Listeneinträge).
  Unit-getestet; in PowerPoint noch nicht ausgeführt.
- **Options-Piktogramme** (Runde 4): Verkehrsmittel der Route und der Entfernungsangabe (`travel-walk`, `travel-bike`,
  `travel-car`, `travel-transit`, `travel-none`) und Phasen der Schaltgeräte und Raumgeräte (`phase-l1`, `phase-l2`,
  `phase-l3`, `phase-3`, `phase-circuit`) in `IconPainter.SharedPaths`; diese Auswahlen erscheinen damit als Klappliste
  mit Piktogrammen.
- **Größere Bedienelemente und Hinweis beim ersten Mal:** Mehr ▸ „Größere Bedienelemente (125 %)“ macht Leiste,
  Kreismenü, Griffe und ihre Trefferflächen ein Viertel größer (Einstellung je Benutzer in `settings.json`; das Layout
  hält auch die größeren Griffe auseinander, UI-Szenario `control-size`). Die erste Auswahl eines Elements mit blauem „+“
  zeigt daneben drei Sekunden lang „Blaues + fügt hinzu, was hier passt“, einmal je Benutzer.
- **Werte über Elemente hinweg (Calc 3):** Wertekarte, Ziehvorschau und Konflikt-Abzeichen rechnen mit den anderen
  Einheiten der Folie als Kontext, damit Zahnradzüge, Riemen- und Kettentriebe, Stromkreise und Antriebsketten über
  mehrere Elemente Drehzahlen, Momente, Ströme und Spannungen weitergeben; eingetragene Werte bleiben im jeweiligen
  Element.
- **Aktionen, die Elemente hinzufügen oder entfernen:** eine Dokument-Aktion eines Elements (etwa „Strahlenbündel
  einfügen“ an einer Lichtquelle) kann Objekte erzeugen oder Objekte anderer Einheiten entfernen; erzeugte werden eine
  neue Einheit, entfernte werden aus ihren Einheiten genommen, alles im Rückgängig-Schritt der Aktion (UI-Szenario
  `ray-bundle`).

## Seitenleisten-Editor (benutzerdefinierter Aufgabenbereich)

Der Menüband-Schalter **Editor** öffnet einen angedockten Aufgabenbereich (`Sidebar/TaskPaneControl`, ProgId
`InventaSketch.AddIn.TaskPane`) mit einem WebView2, das denselben Editor wie das Web-Add-in (`sidebar.html`) aus
`AddIn\App` lädt. Der Editor spricht über `window.chrome.webview` mit dem Add-in (`combridge.ts` ↔ `SidebarBridge`):
`units`-Nachrichten tragen kompakte Modelle, die das Add-in mit der vollen C#-Engine nativ zeichnet; die ausgewählte
Einheit wird als `selection` zurückgemeldet. Live-Synchronisation ist standardmäßig an. Ein Klick auf ein
Bibliothekselement fügt es sofort auf der Folie ein und wählt es aus.

## Installation (pro Benutzer, ohne Administratorrechte)

**Für Anwender:** `scripts\package-com.ps1` (läuft auch in `scripts\build.ps1`) baut `dist\InventaSketch-AddIn` und
`dist\InventaSketch-AddIn-<version>.zip`: entpacken, PowerPoint schließen, `Install.cmd` doppelklicken; Entfernen
mit `Uninstall.cmd`. Das Paket enthält die Release-Binärdateien, den Seitenleisten-Editor (`AddIn\App`) und die
Registrierungsskripte. Bei einem Update bereitet das Installationsprogramm Binärdateien und Seitenleiste vor und
tauscht erst dann die installierten Dateien aus. Schlägt die Registrierung fehl, stellt es den vorherigen Dateistand
wieder her. PowerPoint muss bei der Installation und der Deinstallation geschlossen sein.

**Startzeit und Schutz vor Deaktivieren.** Office misst die Startzeit von Add-ins, deaktiviert langsame und setzt dabei
ihre Registrierung zurück. Die Modulbibliothek (etwa 0,7 s kaltes JIT) entsteht deshalb in einem Hintergrund-Thread;
PowerPoint erhält das Menüband aus `%LOCALAPPDATA%\InventaSketch\ribbon-<de|en>.xml`, einem an den installierten Build
gebundenen Cache (Modulversions-Id sowie Name, Größe und Zeit jeder InventaSketch-Assembly), den `install.ps1` direkt
nach dem Registrieren vorwärmt und das Add-in auffrischt, sobald die Bibliothek bereit ist. Wie Slidemax (B80) schreibt
`Resilience` nach dem Start und beim Beenden den Eintrag in `DoNotDisableAddinList` und `LoadBehavior = 3` und hebt eine
harte Deaktivierung nach einem Absturz auf (nur eigener Benutzer; Gruppenrichtlinien bleiben unberührt).

**Installieren aus einer Automatisierung:** Registry-Schreibzugriffe aus einem Prozess in einem App-Container (zum
Beispiel einer Shell der Claude-Desktop-App) werden virtualisiert und sind für ein aus dem Startmenü gestartetes
PowerPoint unsichtbar. `Install.cmd` (oder `install.ps1`) über `explorer.exe` starten, damit es im normalen
Benutzerkontext läuft, und mit einem ebenso gestarteten PowerPoint prüfen.

**Für Entwickler:**

```powershell
.\scripts\install-com.ps1      # Release bauen, nach %LOCALAPPDATA%\InventaSketch\AddIn kopieren, registrieren (HKCU)
.\scripts\unregister-com.ps1   # Registrierung entfernen
```

Vor der Installation PowerPoint schließen. Das Web-Add-in wird automatisch ausgeblendet, solange das COM-Add-in
installiert ist (`EquivalentAddins`, ADR-0004).

## UI-Szenarien (PowerPoint, lokal ausführen)

`tests/powerpoint-com` enthält skriptgesteuerte Prüfungen des installierten Add-ins im echten PowerPoint: Jedes Szenario
startet ein eigenes PowerPoint (über den Explorer) mit leerer Folie, steuert das Add-in über sein Automatisierungsobjekt
(`Insert`, `Command`, `ScreenRect`, `LibraryItems`) und die Maus (DPI-bewusst), liest Zahlen aus den an den Formen
gespeicherten Skizzenmodellen zurück, macht Bildschirmfotos und beendet PowerPoint ohne Speichern. Gemeinsame
Hilfsfunktionen liegen in `IskPowerPoint.psm1`.

```powershell
.\scripts\package-com.ps1; .\dist\InventaSketch-AddIn\Install.cmd   # zuerst den aktuellen Stand installieren
.\tests\powerpoint-com\Invoke-IskScenarios.ps1 -List                 # Szenarien
.\tests\powerpoint-com\Invoke-IskScenarios.ps1 -Name explode-linkages
.\tests\powerpoint-com\Invoke-IskScenarios.ps1                      # alle
```

- PowerPoint muss geschlossen sein: Der Lauf startet nicht, solange es offen ist, und berührt so nie offene
  Präsentationen.
- Während eines Laufs Maus und Tastatur nicht benutzen; die Szenarien klicken und ziehen auf dem Bildschirm.
- Bildschirmfotos und das Add-in-Log landen in `local-resources/powerpoint-tests/<Zeitstempel>/<Szenario>/`
  (von Git ignoriert); sie zeigen, was Zahlen nicht zeigen (Leiste, Brücken, Vorschauen).
- Der Exit-Code ist die Zahl der fehlgeschlagenen Szenarien. Szenarien mit Bildschirmpositionen („+“ der Leiste, „+“ an
  Enden) hängen vom aktuellen Layout ab und sind eine Release-Prüfung, kein Teil von `build.ps1`.

## Geprüft

Siehe die englische Fassung (Abschnitt „Verified“) für die vollständige Liste der am 2026-11-20 in PowerPoint 16.0
(Build 20527, Windows 11, 200 % DPI) geprüften Abläufe: Einfügen, Fangen beim Ziehen/Skalieren/Drehen,
Zweipunkt-Pfeil, Punktbearbeitung, Typumwandlung, schwebende Leiste, Kreismenü, Seitenleisten-Synchronisation,
Tastatur.

Zehn Module (gleiche Umgebung, aus dem Paket mit `install.ps1` installiert, 2026-11-20 abends):

- Das Add-in lädt mit 681 Bibliothekselementen in 59 Kategorien (ca. 0,9–1,1 s); das Menüband zeigt eine Gruppe je
  Modul, die bei geringerer Breite zu Gruppenmenüs mit kompakten Kategorie-Galerien zusammenklappt; Beschriftungen mit
  „&“ werden richtig angezeigt.
- Je ein Element aus Kinematik, Elektro, Maschinen, Fahrzeuge, Architektur und Diagramme nativ eingefügt
  (Folienexport geprüft). Ein Auto aus der Galerie wurde am Mauszeiger platziert; die Leiste zeigt eigene abstrakte
  Symbole für Draufsicht, Seiten-, Vorder- und Rückansicht.
- Dabei behoben: Mittig ausgerichteter Text in nativen Textfeldern lag um eine halbe Feldbreite zu weit links (neue
  Textfelder passten sich an ihren leeren Text an, bevor die automatische Größe abgeschaltet war) – Titel von UML/ER,
  Maßzahlen und Unterstreichungen sitzen jetzt richtig.

Kreismenü, Eingabedialog und abhängige Einheiten (gleiche Umgebung, 2026-11-20 abends):

- Kreismenü: höchstens acht Einträge im Ring (wichtige zuerst: Löschen, Typ/Beschriftung nur für Linientypen,
  Ansichten, Duplizieren, Drehen), alles Weitere ohne Dopplungen unter „Mehr ▸“; Beschriftungen brechen auf die
  Sehnenbreite des Sektors um (zwei Zeilen, kleinere Schrift oder „…“), eine Pille unter dem Ring zeigt den vollen
  Text eines gekürzten Eintrags; die aktive Ansicht ist am Rand markiert.
- Ein Rechtsklick bis 6 logische Pixel neben einer ausgewählten dünnen Einheit öffnet das Kreismenü; der Maus-Hook
  schluckt die Freigabe jedes von ihm geschluckten Drückens (und bleibt bis dahin installiert), daher erscheint das
  native PowerPoint-Kontextmenü nicht mehr.
- Eingabeaktionen: „Mehr ▸ → Dicke…“ an einer Wand öffnete den Dialog (Layout aus Schriftmaßen, korrekt bei 200 % DPI);
  365 mm machten die Wand 10,3 pt dick und zeichneten die angeschlossene Wand neu („Redrew 1 dependent unit(s)“); ein
  Strg+Z nahm beides zurück.

UX-Runde (2026-11-20, nach Rückmeldung des Maintainers):

- Menüband: Werkzeuge (Editor, Einrasten, Kontextleiste, Schwarz-Weiß, Verankern, kleines Info mit Logo), dann
  **Beschriftung** (Beschriftung, Abbildungen und Grundformen), dann je Fachmodul eine Gruppe. Menüband-Bilder
  werden als 32-Bit-DIB mit Alphakanal übergeben (aus Slidemax übernommen), daher ohne weißen Kasten im dunklen Office.
- **Schwarz-Weiß** ist ein umkehrbarer Schalter: Er setzt `DocumentSettings.Monochrome` an jeder Einheit der Folie und
  zeichnet neu; der Zeichenplan bildet alle Farben (Linien, Füllungen, Text, Markierungen) auf Schwarz/Weiß ab und
  entfernt durchscheinende Füllungen. Erneutes Klicken stellt die Farben wieder her.
- **Linienstärken** (Menü neben Schwarz-Weiß, 25.11.2026): die ISO-128-Liniengruppe der InventaSketch-Elemente der
  Folie – 0,25, 0,35, 0,5 (Standard, darin sind die Elemente entworfen), 0,7 oder 1 mm für breite Linien; alle anderen
  Linienrollen skalieren mit (schmale Linien bleiben halb so breit), eine eigene Linienbreite des Elements gilt weiter.
  Schwarz-Weiß und Liniengruppe sind ein **Folienstil** im Folien-Tag `ISK_STYLE` (`OnSlide/SlideStyle.cs`): Jede auf
  der Folie gezeichnete Einheit übernimmt ihn, später eingefügte Elemente passen also zu den vorhandenen. Folien ohne
  das Tag behalten die Einstellungen jeder Einheit.
- **Akzentfarbe** (Menü neben Linienstärken, 25.11.2026): eine Farbe für die farbigen Teile aller
  InventaSketch-Elemente der Folie – Blau, Petrol, Grün, Orange, Rot, Violett, Schiefer oder die Originalfarben. Farbige
  Teile übernehmen Farbton und Sättigung des Akzents und behalten ihre Helligkeit (helle Füllungen bleiben hell);
  Schwarz, Weiß, Grautöne und die gedeckten Blaugrautöne von Gehäusen bleiben (`Accents` im Core). Teil des Folienstils
  (`accent=` in `ISK_STYLE`); eine eigene Formatierung des Elements gilt weiter, Schwarz-Weiß kommt danach. In PowerPoint
  geprüft (Szenario `line-group`). Das Szenario prüft auch, dass das Menüband geladen ist (`RibbonLoaded`): PowerPoint
  verwirft ein ungültiges Menüband-XML stillschweigend – ein leeres `tag`-Attribut hat genau das einmal ausgelöst.
- **Text**: Doppelklick auf eine ausgewählte Einheit, der Leistenknopf „Text“ oder „Text …“ im Kreismenü bearbeiten
  ihren Haupttext (Objekttext, Bezugszeichen, Name oder Beschriftung; bei Tabellen die Zellen in einer Zeile, „|“ zwischen Spalten, „\n“ zwischen Zeilen).
- **Einfügen …** in Kreismenü und Leiste (das Einfügefeld) bietet passende Elemente zuerst an
  (`ObjectType.Companions`, sonst dieselbe Kategorie, immer Bezugszeichen/Bezugslinie/Pfeil), in derselben Art von
  Ansicht. Die Wahl setzt das Element dorthin, wo es hingehört (`Fitting.Place`), gekoppelt und ausgewählt: Zahnrad, Lager
  oder Rad auf die gewählte Welle (Nabe auf der Achse, an einer freien Stelle), Zahnrad neben Zahnrad im Eingriff (unten,
  oben, rechts oder links, wo es nichts überdeckt), Welle durch die Nabe eines Teils, Lager neben einem Zahnrad auf dessen
  Welle. Seine Auswahlen (Welle-Nabe-Verbindung fest / schiebend / lose …) stehen dann in der Leiste. Elemente ohne solche
  Regel starten das Einfügen am Mauszeiger mit Fangen.
- **Verankern** (standardmäßig an): an einem anderen Element eingerastete Linienenden speichern eine Anbindung (mit
  Pin-ID) und folgen, wenn das Element verschoben, gedreht oder skaliert wird (ein Rückgängig-Schritt); wird die Linie
  selbst verschoben, lösen sich ihre Enden. Geprüft: ein am Zahnradrand eingerasteter Pfeil folgte dem gezogenen Zahnrad.
- **Kopplung** (bei eingeschaltetem Verankern; mit Alt frei bearbeiten; `Coupling.Propagate` in Core, über Einheiten
  hinweg angewendet von `SketchUnits.RedrawDependents`): Zahnräder, deren Teilkreise sich berühren, bleiben im
  Eingriff. Wird ein Rad vom Partner weggezogen (oder herangeschoben), skalieren beide um denselben Faktor, das
  Übersetzungsverhältnis bleibt und der Partner behält seinen Mittelpunkt; ein wachsendes Rad (Größe, Zähnezahl)
  schiebt seine Partner samt Wellen und restlichem Getriebezug entlang der Mittenlinie. Zahnräder, Lager und Naben,
  deren Nabe auf einer Wellenachse liegt, folgen der Welle (verschieben, drehen, strecken); ein Rad ohne Eingriff
  gleitet allein verschoben auf ihr. Ein Rad im Eingriff bleibt in Seitenansichten in seiner Eingriffsebene: entlang
  der Achse gezogen bleibt es stehen, quer dazu ändern sich Achsabstand und beide Durchmesser
  (`Coupling.LockedSlideAxis`). Mit Alt oder offenem Schloss gleitet es; beide Räder zusammen verschieben die
  Eingriffsebene. Ein schematischer Planetenträger gleitet auf seinen Bolzen und ändert seine Breite, während der
  Planet stehen bleibt (`Anchor.SlidingSupport`). Rad und Welle mit gleicher Nabe (Stirnansicht) bewegen sich
  gemeinsam. Beim Skalieren eines Rads im Eingriff rastet es nicht mehr am Partner ein. Geprüft am 21.11.2026: ein um
  9,35 mm weggezogenes Rad skalierte beide Räder um 1,37 im Eingriff. Eingriffsebene und Planetenträger geprüft am
  24.12.2026 (Szenario `side-locks`).
- **Was verbunden ist (Schloss-Marker):** Eine ausgewählte Einheit zeigt neben jeder Stelle, an der sie ein anderes
  Element berührt und ihm folgt (`Links.For`), ein kleines Schloss: Zahnräder im Eingriff (auf der Mittenlinie), Teile
  auf einer Welle (an der Nabe), konzentrische Teile, zusammenpassende Montageflächen wie Roboterflansch und Greifer
  (`LinkKind.Mounted`), angedockte Linienenden. Geschlossenes blaues Schloss: gekoppelt, bewegt oder skaliert sich mit.
  Offenes graues Schloss: berührt, aber gelöst, oder ein Linienende liegt auf einem Anschluss, ohne angedockt zu sein.
  Beim Überfahren steht da, was es ist und was ein Klick tut („Eingriff mit Stirnrad: gekoppelt – Klick löst“); ein
  Klick schaltet um (`Links.Toggle`, ein Rückgängig-Schritt). Ein gelöstes Paar wird an beiden Objekten gespeichert
  (`SketchObject.Released`) und vergessen, sobald sie sich nicht mehr berühren; wieder zusammengefangene Teile sind
  also wieder gekoppelt. Die Marker sitzen neben dem Berührpunkt, damit man ein Zahnrad weiter an seiner Mitte und eine
  Linie an ihrem Ende ziehen kann. Nur bei eingeschaltetem Verankern. Geprüft am 24.12.2026: `module-lock-cycle` (je
  ein Element aus 19 Modulen: verbinden, verschieben, skalieren, lösen, wieder koppeln) und `mount-lock-cycle` (Roboter
  mit Greifer, Motor mit Welle).
- **Unterbrochenes Ziehen:** Kommt das Loslassen der Maustaste nicht im Add-in an, endet das Ziehen an der letzten
  Zeigerposition, statt am Zeiger zu kleben. Während PowerPoint selbst eine Form zieht oder skaliert, liest das Add-in
  die neue Lage erst nach dem Loslassen.
- **Antriebe, Riemen und Ketten:** Ein Motor, eine E-Maschine oder ein Verbrennungsmotor auf einer Welle nimmt die Welle
  (samt ihren Teilen) mit, wenn man ihn verschiebt (`ObjectType.DrivesShaft`); ein Zahnrad gleitet weiter auf seiner Welle.
  Riemen und Ketten, deren Endnaben auf zwei Scheiben oder Kettenrädern liegen (`ObjectType.SpansHubs`), folgen einer
  verschobenen Scheibe: der Trum streckt und dreht sich, die andere Scheibe bleibt; ihr Schloss-Marker sagt „Läuft über
  Riemenscheibe“.
- **Eine Liniensprache (verlängern, weiterzeichnen, Ecken, Abzweige, teilen, verbinden):** alle linienartigen Elemente
  verhalten sich gleich: Leitungen, Busleitungen, Leitungsführungen, Leiterbahnen, Fluidleitungen, Straßen, Bahnlinien,
  Flüsse, Routen, Fahrbahnmarkierungen, Trajektorien, Fahrstreifenmodelle, Wände, Polylinien sowie einfache Linien und
  Pfeile (beim Weiterzeichnen werden sie zur Polylinie mit denselben Spitzen). Ein freies Ende zeigt ein blaues „+“:
  Ziehen zeichnet die Linie weiter (Loslassen setzt den Punkt; jeder weitere Klick setzt eine Ecke; Doppelklick, Enter,
  Esc oder Rechtsklick beendet; der letzte Punkt dockt wie ein Linienende an); ein Klick darauf öffnet das Einfügefeld
  mit dem, was dort passt (seit 25.11.2026 teilen sich Verlängern und Verbinden das eine „+“). Ein Klick auf eine Ecke wählt sie aus: die Leiste
  bietet „hier teilen“ und „entfernen“ (Piktogramme mit Tooltip); ein geschlossener Umriss (Raum, Fläche, Schraffur-
  Polygon, geschlossene Wand) wird an der Ecke stattdessen geöffnet. Ein Ende auf ein freies Ende einer Linie derselben
  Art fallen lassen verbindet beide. Wände bekommen T-Stöße als Abzweig (die abzweigende Wand dockt an der Mittellinie an
  und folgt ihr). `Polylines.Extend`, `Split`, `Join`, `ObjectType.IsClosed`, `ObjectType.CornerType`. Geprüft in
  PowerPoint am 21.11.2026: Verlängern durch Ziehen, Weiterzeichnen mit zwei Klicks und Esc, Teilen an einer Ecke.
- **Umschalt: 15°-Schritte.** Beim Setzen des zweiten Linienpunkts, Verlängern, Weiterzeichnen, Abzweigen oder Ziehen
  eines Linienpunkts rastet mit Umschalt die Richtung vom vorigen Punkt in 15°-Schritten ein (anderes Fangen ist dabei aus).
- **Kreuzungen von Leitungen und Rohren:** Wo eine Leitung oder ein Rohr eine andere derselben Art kreuzt, zeichnet die
  obere (später gezeichnet, weiter vorn auf der Folie) eine kleine Brücke (`ObjectType.HopsAtCrossings`, `Crossings`;
  je Linie abschaltbar: Leisten-Piktogramm „Brücken“). Eine ausgewählte Leitung zeigt neben jeder Kreuzung ein
  Knotenpunkt-Symbol (Tooltip „Hier verbinden“); ein Klick teilt die Linie dort und dockt beide Teile an der anderen an
  (`Crossings.Connect`): Verbindungspunkte, und Verbindungsexporte zählen es. Einheiten rendern mit den anderen Einheiten in
  der Stapelreihenfolge der Folie (`SketchUnits.WithContext(own, others, z)`). Geprüft in PowerPoint am 21.11.2026: die obere
  Leitung springt, Verbinden ergibt drei Leitungen mit angedockten Enden, Rückgängig stellt her.
  **Abzweig ⇄ Brücke (26.11.2026):** Die ausgewählte Linie zeigt außerdem an jedem Abzweig, an dem sie beteiligt ist (ihr
  eigenes Ende an einer anderen Linie angedockt oder fremde Enden an ihr), ein Brücken-Symbol (ein Strich, der über einen
  anderen springt; Tooltip „Hier Brücke (nicht verbunden)“); ein Klick macht aus dem Abzweig wieder eine Kreuzung mit
  Brücke (`Crossings.Disconnect`: zwei Enden, die von gegenüberliegenden Seiten kommen, werden zu einer Linie verbunden,
  ein einzelner Abzweig wird 3 mm über die andere Linie hinaus verlängert), ein Rückgängig-Schritt, über alle Einheiten
  zurückgeschrieben (`CommitAcrossUnits`). Eine Leitung, deren eigenes Ende an einem Abzweig sitzt, und ein
  Verbindungspunkt (`elec.junction`, er wird dabei entfernt) bieten „Als Brücke (nicht verbunden)“ auch in der Leiste an
  (Typaktion `elec.bridge`). Bei zwei ausgewählten, sich kreuzenden Leitungen oder Rohren bietet die
  Mehrfachauswahl-Leiste „Verbinden (Abzweig)“ (`Crossings.ConnectBetween`), bei Linien an einem gemeinsamen Abzweig
  „Als Brücke (nicht verbunden)“. In PowerPoint noch nicht geprüft.
- **Bau-Griffe für Baugruppen (Getriebe, Antriebsstränge, E-Antriebe):** Ein ausgewähltes Zahnrad, Hohlrad, eine Welle,
  E-Maschine oder ein Verbrennungsmotor zeigt an jedem freien Andockpunkt ein blaues „+“ (`Building.Ports`): die Seiten
  eines Zahnrads (alle vier in Stirnansicht, oben und unten, wo die Achse in der Zeichenebene liegt,
  `ObjectType.MeshDirections`), innen im Hohlrad (Planet), die freien Enden einer Achse (nächster Wellenabschnitt,
  Kupplung, Lager, E-Maschine, Rad …), eine freie Nabe (Welle; ihr „+“ sitzt oben rechts außerhalb). Ein Klick auf ein
  „+“ legt das Passende als Vorschaubilder in die Leiste; ein Klick darauf dockt es an, gekoppelt und ausgewählt
  (`Building.Place`). Ziehen am „+“ eines Wellenendes streckt die Welle, die Teile darauf bleiben an ihrem Platz
  (`Building.StretchEnd`, ohne Kopplung für diese Änderung). Die „+“ halten Abstand zu PowerPoints Größen- und Drehgriffen.
  Geprüft in PowerPoint am 21.11.2026: Gegenrad an einem Griff angedockt, Lager am Wellenende, Welle durch Ziehen
  verlängert, Lager blieb an seinem Platz.
- **Bewegungsmodus („Bewegen“ im Menüband und in der Leiste beweglicher Teile):** Ziehen bewegt nur so, wie es technisch
  geht. Ein Zahnrad, Steg oder eine Scheibe in Stirnansicht dreht sich um die eigene Mitte, und der ganze Getriebezug dreht
  live beim Ziehen mit (`GearTrain`: Außen- und Inneneingriff mit der Willis-Gleichung für Planeten, Teile fest auf einer
  Welle, Stufenräder, Riemen und Ketten, Kegelradpaare nach Zähnezahl (25.11.2026; Kegelräder gibt es nur von der Seite, sie
  behalten daher ihre Zeichnung, aber die Übersetzung läuft durch ein Winkelgetriebe und der Eingriffs-Tooltip zeigt i; im
  Ausgleichsgehäuse laufen die Räder lose und das Gehäuse wirkt als Steg), feste
  Stege; offene Drehzahlen werden 0 gesetzt, Hohlräder und Stege zuerst, sodass
  ein gehäusefestes Hohlrad herauskommt). Planeten laufen mit dem Steg um; Achsabstände und Größen ändern sich nie. Ein
  vordefiniertes Koppelgetriebe dreht seine Antriebskurbel um den Gestelldrehpunkt. Umschalt: 15°-Schritte; der Winkel
  steht am Drehpunkt; Loslassen übernimmt (ein Rückgängig-Schritt, angedockte Bezugslinien folgen). Nicht gespeichert:
  PowerPoint startet im Bearbeitungsmodus. Ein Teil in Stirnansicht mit dem Drehgriff zu drehen (Bearbeitungsmodus) treibt
  seinen Zug ebenfalls an (`Coupling.Propagate`). Der Schloss-Tooltip eines Eingriffs zeigt die Übersetzung („Eingriff mit
  Stirnrad (i = 1,8)“). Geprüft in PowerPoint am 21.11.2026: eine um 90° gedrehte Sonne drehte Steg und Planeten um 24,9°
  (Hohlrad fest), wie berechnet.
- **Koppelgetriebe selbst bauen:** Ein Gliedende, das auf einem Gelenk eines anderen Glieds losgelassen wird, dockt dort an
  und folgt ihm (`Attachments.For` mit der Punkt-Id, `SketchDocument.ResolvePoints`); Glieder docken auch an
  Gestelldrehpunkten, Gelenksymbolen und Schiebern an. Ein ausgewähltes Glied zeigt an jedem freien Gelenk ein blaues „+“:
  das nächste Glied (gleiche Länge, um 60° abgeknickt, damit eine Kette zwischen zwei Gestellpunkten beweglich ist), einen
  Gestelldrehpunkt (das Glied dockt an seinem Drehpunkt an), ein Gelenk oder einen Schieber. Die Leiste zeigt den
  Freiheitsgrad der Kette („F = 1“, Grübler, Tooltip mit Gliedern und Gelenken). Im Bewegungsmodus zieht Ziehen an einem
  Glied dessen nächstgelegenes Gelenk: die Kette folgt live bei konstanten Gliedlängen, Gestellpunkte bleiben, Schieber
  bleiben auf ihrer Führung (`Linkage.Drag`, positionsbasiertes Lösen der Zwangsbedingungen ab der aktuellen Lage, damit
  die Einbaulage erhalten bleibt); Loslassen übernimmt in einem Rückgängig-Schritt. Beim Nachführen von Anbindungen gewinnt
  jetzt ein typeigener Box-Anker vor der allgemeinen Box-Mitte mit gleicher Id (ein Glied am Gestelldrehpunkt landete vorher
  auf der Box-Mitte). Geprüft in PowerPoint am 21.11.2026: ein mit den „+“ gebautes Viergelenk (Gestell, Kurbel, Koppel,
  Schwinge, Gestell), F = 1, Kurbel gezogen: alle Gliedlängen gleich geblieben (30,10 / 30,10 / 32,38 mm), Gestellpunkte am
  Platz.
- **UI/UX-Runde 24.11.2026 (siehe die UX-Regeln in der Roadmap):**
  - *Leiste nur mit Sinnvollem:* Spiegeln und Drehen erscheinen nur, wenn sie die Zeichnung ändern (`Symmetry` auf
    der gezeichneten Geometrie samt Pfeilspitzen); ein Kreis, ein Zahnrad in Stirnansicht oder ein symmetrisches Lager
    zeigen keinen dieser Knöpfe.
  - *Einfügefeld:* ein Einfügen-Knopf für jedes Element (auch im Kreismenü, und Strg+Leertaste überall auf der Folie)
    öffnet ein Suchfeld am Zeiger: zuerst, was zur Auswahl passt („passt“, wird an seinen Platz gesetzt), dann zuletzt
    Verwendetes; Tippen durchsucht die ganze Bibliothek (`LibrarySearch`: beide Sprachen, Umlaute = ae/oe/ue/ss,
    Ansicht der Auswahl bevorzugt). Ein Klick auf ein Anbau-„+“ öffnet dasselbe Feld direkt am „+“ mit den dort
    andockenden Teilen zuerst, „Ändern in …“ nach dem Schnelleinfügen öffnet es mit dem, was das neue Element werden
    kann. Die früher an die Leiste angehängten Vorschaubilder sind entfallen.
  - *Leiste für Mehrfachauswahl:* Bei zwei oder mehr ausgewählten InventaSketch-Elementen bietet eine Leiste eine
    Ansicht für alle, Mitten auf eine Zeile oder Spalte, gleichmäßiges Verteilen und Neunummerieren der Bezugszeichen in
    Lesereihenfolge (`Arrange`) – jeweils nur, wenn es etwas ändert. Das native PowerPoint-Format bleibt verfügbar.
    Verbundene Diagrammelemente (Flussdiagramm, UML, BPMN, ER) bekommen außerdem „Als Diagramm anordnen, von oben nach
    unten / von links nach rechts“ (25.11.2026, `DiagramLayout`): eine Modelländerung der ausgewählten Einheiten, danach
    werden die daran angedockten Verbinder neu gezeichnet (`RedrawDependents`); Szenario `diagram-layout` (drei
    verstreute Schritte stehen danach in einer Spalte, die Pfeile verbinden sie).
  - *Baugruppen:* „Baugruppe auswählen“ wählt alle mit der Auswahl gekoppelten Teile; Tab/Shift+Tab wechselt durch
    sie. Der Ansichtswechsel eines ausgewählten Getriebezugs hält ihn funktionsfähig (`AssemblyViews`): in die
    Stirnansicht werden Teile einer Welle konzentrisch und Eingriffe behalten ihren Achsabstand, zurück ins Schema/die
    Seitenansicht klappt der Zug auf, kämmende Räder liegen in einer Ebene, Teile einer Welle hintereinander. Jedes Teil
    behält in jeder Ansicht seinen Teilkreis.
  - *Live-Vorschau der Kopplung:* Beim Ziehen und Skalieren werden Nachbarn, die die Kopplung beim Loslassen
    verschiebt oder skaliert (kämmende Räder, Riemen, Wellen am Motor), blau mitgezeichnet.
  - *Fangbeschriftung:* Beim Ziehen steht am Fangziel, worauf das Teil andockt („Teilkreis“, „Achse“, „Bolzen 2“,
    „Gelenk 1“).
  - *Kegelradpaare:* Kegelräder mit gemeinsamer Kegelspitze und gekreuzten Achsen kämmen; verschiebt man eines, folgt
    das Gegenrad.
  - *Koppelkurven:* Ein Glied einer selbst gebauten Kette mit F = 1 bietet „Bahnkurve zeichnen“: die Kurbel dreht einmal
    ganz (oder in beide Richtungen bis zum Anschlag), die Bahn des Gliedendes wird als Bahnkurve eingefügt
    (`Linkage.Trace`). „Zwischenlagen“ fügt vier gestrichelte graue Kopien der Kette über den Kurbelbereich verteilt als
    ein Element ein (`Linkage.Poses`). Geprüft in PowerPoint am 24.11.2026 (Szenario `linkage-extras`).
  - *Format übertragen:* Bei mehreren ausgewählten Elementen gibt „Wie das erste“ den übrigen gleichen Typs Ansicht,
    Parameter und Stil des ersten (`Arrange.MatchFormat`).
  - *Gebäudetechnik:* ausgewählte Installationen (Modul `building-services`) wechseln mit den Ansichtsknöpfen der
    Mehrfachauswahl zwischen Grundriss, Schnitt und Schema; x und Breiten bleiben, die Montagehöhe setzt die Elemente im
    Schnitt, und der Grundriss kommt exakt zurück (`ObjectType.AssemblyViewSwitch`, `ServiceViews`).
  - *Stückliste:* Das Element „Stückliste“ (`ann.partslist`, Kategorie Beschriftungen) listet die Teile der Folie –
    Position, Bezugszeichen (wenn ein Teil eines hat), Benennung, wahlweise Typ, Menge – und wird bei jedem Hinzufügen,
    Ändern oder Löschen eines Teils neu gezeichnet (`PartsList`, `ObjectType.DependsOnAllParts`).
  - *Maß zwischen zwei Teilen:* Bei genau zwei ausgewählten Teilen fügt die Mehrfachauswahl-Leiste ein paralleles Maß
    zwischen ihren Achsen ein (Nabe, sonst Teilkreismitte, sonst Mitte), an beiden angedockt (`Arrange.MeasurePoint`).
  - *Zerlegen über eine andere Ansicht:* Eine Baugruppe ohne Teile-Rezept in ihrer Ansicht wird in einer Ansicht mit
    Rezept zerlegt und zurückgeschaltet – ein Schema-Planetensatz wird zu Schema-Einzelteilen. Ein
    Kegelraddifferential zerfällt in das neue Teil Ausgleichsgehäuse (`mech.diffcase`: Korb, Ausgleichsbolzen,
    Tellerrad), zwei Achswellenräder und zwei Ausgleichsräder, die an der gemeinsamen Kegelspitze kämmen (25.11.2026).
- **Vordefinierte Koppelgetriebe zerlegen:** Viergelenk und Schubkurbel zeigen ebenfalls „In Einzelteile zerlegen“ in der
  Leiste: sie werden zu Gestelldrehpunkten, Gliedern und einem Schieber in der aktuellen Stellung, aneinander angedockt
  (Teile-Rezepte mit Punkten, Andockungen und Ausrichtungsanker, `PartSpec.Points`, `PartSpec.Docks`,
  `PartSpec.AlignAnchor`), also ein selbst gebautes Koppelgetriebe mit F = 1, das sich Teil für Teil bearbeiten und im
  Bewegungsmodus ziehen lässt. Geprüft in PowerPoint am 21.11.2026. Ebenfalls zerlegbar sind der Kniehebel
  (Gestelldrehpunkt, zwei Glieder, Schieber auf der senkrechten Führung), das Schnellrücklaufgetriebe (zwei
  Gestelldrehpunkte, Kulissenschwinge, Kurbel mit Gleitstein im Schlitz der Schwinge, Koppel, Stößelschieber) und die
  Kreuzschubkurbel (Gestelldrehpunkt, Kurbel mit Gleitstein im Schlitz der Jochplatte, Schieber am Schlitzende und am
  Stangenende). **Kulissen:** Zweigelenkglieder und Platten bieten Schlitze entlang ihrer Kanten an (Rails `slot0` …);
  ein dort angedocktes Gliedende gleitet im Bewegungsmodus am Glied entlang (Gleitstein im Schlitz, im Freiheitsgrad als
  höheres Paar gezählt). Geprüft in PowerPoint am 21.11.2026: alle drei werden zerlegt, und das Ziehen der Kurbel des
  zerlegten Schnellrücklaufgetriebes im Bewegungsmodus hält die Gliedlängen und den Gleitstein im Schlitz. Das Kurvengetriebe zerfällt (25.11.2026) in einen
  Gestelldrehpunkt, eine Kurvenscheibe als Einzelteil (`kin.cam.disc`) und den Stößel als Gleitstein auf seiner
  Führung; Drehen der Scheibe im Bewegungsmodus bringt den Stößel an seinen neuen Kontakt (`Cams`), mit der daran
  angedockten Kette.
- **Getriebe selbst bauen:** Ein Planetenträger (`mech.carrier`, Stirn- und Schemaansicht, 2–8 Bolzen, Scheibe oder
  Arme, „fester Steg“ mit Gestellsymbol) ist ein eigenes Teil. Seine Bau-„+“ bieten an jedem freien Bolzen einen Planeten
  (so groß, dass er mit vorhandener Sonne oder vorhandenem Hohlrad kämmt) und in der Mitte Sonnenrad, Hohlrad (passend zu
  den Planeten) oder Welle; das „+“ in der Mitte eines Sonnenrads bietet einen Steg mit Platz für Planeten
  (Bolzenradius 1,8 × Sonne). Planeten auf den Bolzen fahren mit dem Steg mit und kämmen mit Sonne und Hohlrad.
  Planetensätze haben 2–8 Planeten und Stufenplaneten (Schema- und Stirnansicht); in den Stirnansichten zerlegt das
  Leisten-Piktogramm „In Einzelteile zerlegen“ einen Satz in Sonne, Planeten, Hohlrad und Steg (`Assemblies.Explode`,
  `ObjectType.Parts`), gekoppelt wie zuvor. Ein Ravigneaux-Radsatz (`mech.gearset.ravigneaux`, 25.11.2026: kleine Sonne
  14, große Sonne 20, kurze Planeten 10, lange Planeten 16, Hohlrad 52, 2–3 Planetenpaare, Schema- und Stirnansicht)
  zerfällt in beide Sonnen, die Planetenpaare, das Hohlrad und einen Steg mit Bolzenpaaren (`mech.carrier` mit
  `paired`, innerer Bolzenkreis und Versatzwinkel); beim Drehen werden die Paare nach Willis gelöst (Hohlrad fest,
  kleine Sonne als Antrieb: Steg −14/38 = Rückwärtsgang; große Sonne fest: 14/34). Kegelräder haben ihre Kegelspitze als Anker: ihre „+“ bieten ein Gegenrad
  oben oder unten (Achsen unter 90°) und ein gegenüberliegendes auf derselben Achse, sodass ein Differential aus
  Achswellenrad, gegenüberliegendem Achswellenrad und Ausgleichsrädern entsteht. Bau-Griffe an Zahnrädern bieten nur
  Teile in derselben Art von Ansicht (keine Seitenansichts-Welle für ein Stirnansichts-Rad). Kegelradpaare sind noch
  nicht gekoppelt (ein Rad zu verschieben verschiebt das andere nicht).
- **Freies Andocken von Beschriftungen auf Flächen:** Bezugslinien, Bezugspfeile, Bezugszeichen und Maße
  (`ObjectType.DocksOnSurface`) docken ein Ende, das irgendwo auf einem anderen Element losgelassen wird, auch abseits der
  Fangpunkte an (`Attachments.OnSurface`: die kleinste Box unter dem Punkt); das Ende folgt dann diesem Element. Geprüft in
  PowerPoint am 21.11.2026: eine Bezugslinienspitze auf einem Rechteck folgte ihm.
- **Ecken und Abzweige von Linien:** Eine ausgewählte Leitung, Fluidleitung, Straße, Bahnlinie, Fluss, Route, Fläche oder
  Polylinie (`ObjectType.InsertablePoints`) zeigt in der Mitte jedes Abschnitts ein „+“ (bei geführten Leitungen auf dem
  gezeichneten Pfad). Klick setzt eine neue Ecke, Ziehen knickt die Linie in einem Zug. Linien mit Abzweigen (benannte
  Schienen) zeigen daneben einen Abzweig-Griff: zu einem Anschluss oder frei ziehen, dann beginnt dort eine neue Linie
  derselben Art (`Polylines.Branch`); ein Klick setzt einen kurzen Stich. Leitungen und Fluidleitungen zeichnen am
  Abzweig einen Verbindungspunkt, Straßen münden ein. Ecken zwischen den Enden rasten ein, docken aber nie an andere
  Elemente an (nur Linienenden). Doppelklick auf eine Ecke entfernt sie. Bereits angedockte Abzweige
  bleiben, wo sie sind (`Polylines.InsertCorner` dockt sie neu an).
- Ansichtswechsel behalten die Proportionen (Bibliotheksvorlagen beider Ansichten; eine gemeinsame Abmessung wie der
  Zahnraddurchmesser behält ihre Länge). Zentrierte Teile (Teilkreis oder Nabe) ändern ihre Größe standardmäßig um die
  Mitte (Strg: gegenüberliegende Kante). Nabensymbole im Schema behalten beim Vergrößern ihre Größe.
- Der Seitenleisten-Editor entfernt auf der Folie gelöschte Einheiten (Nachricht `present` bei jedem Auswahlwechsel).

Formatierungsgruppen (2026-11-20): Das Register lautet Struktur | Werkzeuge | Beschriftung | Farbe | Text | Layout |
Elemente, wie in Slidemax. Struktur, Farbe und Text nutzen Office-eigene Steuerelemente (neue Folie, Einfügen, Format
übertragen, Schrift-/Füll-/Konturfarbe, Schrift, Größe, fett … Aufzählungen); Layout ergänzt Anordnen, Gruppieren,
eigene Knöpfe für gleiche Höhe/Breite/Größe, Formgröße, Ausrichten und Verteilen (zur Auswahl, eine einzelne Form zur
Folie) und Tauschen (aus Slidemax übernommen). Die Fachmodule sind je ein großes Menü in „Elemente“, damit das Register
auf Laptop-Bildschirme passt (schmale Fenster klappen Layout und Elemente zu Menüs zusammen); Grundrisse und TGA teilen
sich ein Menü „Gebäude & TGA“ (25.11.2026), weil beide auf demselben Plan gezeichnet werden. Formatierungen mit diesen
Steuerelementen an InventaSketch-Einheiten bleiben erhalten: jede gezeichnete Form merkt sich ihr gerendertes Aussehen
(Tag `ISK_FMT`), beim Einlesen werden Abweichungen (Linienfarbe und -stärke, Füllung, Textfarbe, Schrift,
Größenfaktor, fett/kursiv/unterstrichen) in den Objektstil übernommen (`NativeFormat`). Geprüft: ein rot gefärbtes
Zahnrad mit 2,5-pt-Linien blieb so, nachdem eine Drehung es neu gezeichnet hatte.

Menü „Extras“ (Werkzeuge-Gruppe, wie das Werkzeuge-Menü von Slidemax, schlank übernommen): Symbol einfügen,
Dezimaltrennzeichen ändern (Komma/Punkt in Zahlen der aktuellen Folie oder der ganzen Präsentation;
InventaSketch-Einheiten bleiben unberührt), Korrektursprache (Deutsch, Englisch UK/USA, weitere über den Office-Dialog;
Auswahl oder alle Folien), Folien senden (ausgewählte Folien als .pptx/.pdf/beides, Outlook-Mail mit Anlage, sonst
Dateien in der Zwischenablage), Folien speichern (.pptx/.pdf, danach geöffnet), Module ein- und ausblenden (in
settings.json als `HiddenModules`; ausgeblendete Module verschwinden aus dem Menüband). Geprüft: das Menü erscheint,
ausgeblendete Module fehlen in „Elemente“.

Rahmenauswahl von Punkten: Ist eine Linie, Polylinie, Leitung oder Wand ausgewählt, zieht Alt + Ziehen daneben einen
Rahmen; die Punkte darin werden ausgewählt (gefüllte Griffe) und bewegen sich gemeinsam, wenn einer davon gezogen wird
(ein Rückgängig-Schritt). Geprüft: zwei von vier Polylinienpunkten wanderten gemeinsam 40 pt nach oben.

Menüband (25.11.2026): Die Gruppen Werkzeuge, Struktur und Farbe zeigen nur Symbole (Namen als Tooltip);
„Linienstärken“ hat ein eigenes Symbol (drei Linien wachsender Stärke); „Module“ ist ein eigener Knopf in der Gruppe
Werkzeuge (welche Module Menüband und Bibliothek zeigen; vorher versteckt im Menü Extras); „Info“ steht am Ende des Menüs
Extras. Später am selben Tag (Maintainer): Das Menü Extras trägt das InventaSketch-Logo und ist das letzte Element der
Gruppe Werkzeuge; „Module …“, „Linienstärken“ und „Akzentfarbe“ sind dort hineingewandert. Alle Symbole des Menübands
werden in den Gerätepixeln des Bildschirms gezeichnet (scharf auf hochauflösenden Bildschirmen). Gruppe Layout: Die
untere Zeile der ersten Spalte enthält den Auswahlbereich, PowerPoints Formenkatalog und „Tabelle“ (nur Symbole);
„Gleiche Höhe“, „Gleiche Breite“ und „Gleiche Größe“ stehen links neben „Positionen tauschen“. Info-Dialog: „Copyright ©
2026 Max Wilfinger“.
Danach erneut (Maintainer): Die erste Gruppe heißt „Grundlagen“ und beginnt mit PowerPoints Formenkatalog (Symbol); das
Menü „Mechanik“ vereint Maschinenelemente (Modul „Maschinenelemente“, vorher „Mechanik“) und Getriebe (Kinematik), die
technische Mechanik ist aus den Grundlagen dorthin gewandert, die Kategorien sind nach Häufigkeit geordnet (Zahnräder,
Wellen, Lager, Kupplungen, Riemen- und Kettentriebe, Gewindetriebe, Federn, Verbindungselemente, Gehäuse,
Antriebspfeile, Mechanismen, Gelenke, Glieder, Bewegung, technische Mechanik); der Umschalter für die Kontextleiste ist
im Menü Extras; die untere Zeile der Gruppe Layout enthält PowerPoints Tabellen-Dropdown, den Auswahlbereich und Bild
einfügen.

Gruppe Prüfen (25.11.2026): Die Befehle, die auf der fertigen Zeichnung arbeiten, stehen gemeinsam am Ende der
Registerkarte – *Kompatibilität* (die Prüfung gegen die Zeichnungsvorschriften von DPMA, EPA, PCT und USPTO; früher anders
benannt) und *Vergleichen* (groß), *Importieren …* und *Daten exportieren*; Gruppe und Prüfung haben eigene Symbole.
Gleiche Namen wie in LibreOffice.

Folien bereinigen (25.11.2026): Prüfen ▸ „Folien bereinigen …“ fragt nach dem Bereich (ausgewählte Elemente, aktuelle
Folie, alle Folien), dem Diagrammmodus (normieren, zufällig verändern, Werte behalten) und Optionen (Kategorien umbenennen,
Texte ersetzen, Metadaten entfernen, Startwert); die Engine bereinigt jede Einheit in einem Rückgängig-Schritt, ein
Bericht nennt die Änderungen und den Startwert. Native PowerPoint-Diagramme, -Tabellen, Notizen, Kommentare und
Dokumenteigenschaften bleiben unverändert (Szenario `clean-slides`).

Dialoge über dem ausgewählten Element (behoben 25.11.2026): Die Hooks auf der Folie lassen Maus und Tastatur in Ruhe,
solange ein anderes Fenster als PowerPoints Hauptfenster vorne ist (Texteingabe, „Ändern in …“, Meldungen, andere
Programme); OK und Abbrechen eines Dialogs über dem ausgewählten Element funktionieren (Szenario `dialog-over-unit`).

Zeichnungen importieren (Prüfen ▸ Importieren …, 25.11.2026): Eine SVG- oder DXF-Datei wird zu einer Einheit aus
nativen, bearbeitbaren Formen – Linien, Polylinien (Bögen, Kurven und Bulges als bearbeitbare Punkte), Rechtecke (mit
Eckenradius), Ellipsen und Texte (`VectorImport` im Core). Mit Einheiten (SVG-Breite/-Höhe in mm/cm/in, DXF
`$INSUNITS`) und wenn sie passt, behält die Zeichnung ihre echte Größe; sonst wird sie in die Folie eingepasst. Farben,
Linienarten, Füllungen, Schraffuren, Blöcke und Bemaßungen werden nicht gelesen. Geprüft: Szenario `vector-import`
(SVG 80 × 50 mm in echter Größe mit 3 mm Eckenradius, ein DXF als zweite Einheit). Unterwegs gefunden und behoben:
Abgerundete Rechtecke aller Module bekommen jetzt ihren Radius (PowerPoint-Anpassung; vorher galt PowerPoints Standard
von einem Sechstel der kurzen Seite).

Korrekturen aus dem Test des Maintainers (25.11.2026):
- Das Einfügefeld (Strg+Leertaste, „+“ mit Auswahl) scheiterte beim zweiten Öffnen („Ungültiger Parameter“ beim
  Zeichnen der Liste): Es gab die zwischengespeicherten Vorschaubilder frei, die es nur geliehen hatte. Das tut es nicht
  mehr.
- „+“ an einem skalierten Element: Das neue Teil übernimmt den Maßstab des Elements (`Building.SourceScale`: seine Größe
  gegenüber dem passenden Bibliothekselement) – quer zur Achse an einem Achsende, sonst das Mittel beider Richtungen,
  auch beim Quick-Add; eine Straße wird Streifen für Streifen fortgesetzt. Geprüft für jedes Element der Bibliothek
  (Engine-Test `BuildAllElementsTests`: 861 Platzierungen und 169 Quick-Adds an um 1,5 skalierten Elementen) und in
  PowerPoint (Szenario `scaled-build`).

Datenexport (Prüfen ▸ Daten exportieren, 2026-11-20): bietet die Fachexporte an, die zu den ausgewählten Einheiten
oder der Folie passen (Stückliste, Verbindungsgraph als Mermaid/GraphML, Netzliste, Bezugszeichenliste), speichert die
Datei und legt den Text in die Zwischenablage. Geprüft: zwei gleiche Stirnräder und eine Welle ergaben eine Stückliste
mit Menge 2.

Varianten (Prüfen ▸ Vergleichen, 2026-11-25): Eine duplizierte Folie behält die IDs der Elemente,
so lässt sich ein Paar „vorher/nachher“ oder „Stand der Technik/Erfindung“ vergleichen. Der Befehl markiert auf der
aktuellen Folie, was sich von der vorherigen unterscheidet (`Variants.Diff` im Core): neue Elemente grün, geänderte
(Typ, Ansicht, Parameter, Text, Lage, Größe oder Punkte) orange, entfernte als grau gestrichelter Rahmen an ihrer
alten Stelle, dazu eine Legende oben rechts. Die Markierungen sind einfache PowerPoint-Formen mit dem Tag `ISK_DIFF`;
ein erneuter Aufruf entfernt sie. Ein Rückgängig-Schritt. Geprüft: Szenario `variants` (ein Zahnrad entfernt, eines
geändert, eines neu → 3 Markierungen und Legende, danach wieder entfernt).

## Bekannte Grenzen / nächste Schritte

- Ein per `New-Object -ComObject PowerPoint.Application` gestartetes PowerPoint listete das frisch registrierte Add-in
  im Test nicht; ein normal gestartetes schon.
- Dunkles Design von Leiste und Kreismenü nur über Rendertests geprüft, noch nicht in einem dunklen Office.
- Auf der Folie noch nicht geprüft: Texteingabedialog, `X`/`Y`/`Umschalt+R`, Kreismenü per Tastatur.
- Als Nächstes: Stilsteuerung (Linie, Füllung, Pfeilspitzen) in der Leiste, Fachexporte (Stückliste, Netzlisten,
  Topologien).
