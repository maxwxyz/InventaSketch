# Robotik-Modul (`robotics`)

Englisches Original: [../../en/modules/robotics.md](../../en/modules/robotics.md)

Roboter, Greifer, Koordinatensysteme, Roboterzellen und Sicherheitseinrichtungen für Folien und schnelle technische
Skizzen. Die vordefinierten Roboter werden per **Vorwärtskinematik** aus ihren Achswerten gestellt und in **Seiten- und
Draufsicht** gezeichnet; die Zeichnung ist daher für beliebige Winkel geometrisch richtig. Arbeitsräume werden aus den
Gliedlängen und Achsgrenzen berechnet.

**Umfang und Grenzen.** Ein Skizzenmodul, keine Robotersimulation, keine Offline-Programmierung und kein Werkzeug für
Sicherheitsauslegung: keine Dynamik, keine Kollisionsprüfung, inverse Kinematik nur für die planaren 2R/3R-Arme
(geschlossene Lösung), keine Sicherheitsabstandsberechnung. Die Standardproportionen sind für die Roboterklasse plausibel, aber keinem Datenblatt
eines Herstellers entnommen. Symbole (Greifer, Lichtvorhang, Scannerfelder, Not-Halt, Zaun) sind eigenständig nach
üblicher Zeichenpraxis gezeichnet; es wird keine Norm wiedergegeben und **keine Normkonformität behauptet**.
Bereichsnamen („Eingeschränkter Raum“, „Kollaborationsraum“) sind reine Beschriftungen.

Das Modul hängt nur von `InventaSketch.Core` ab. Es zeichnet seine Armgeometrie selbst (es nutzt das Kinematik-Modul
nicht), folgt aber demselben Muster wie dessen Mechanismen: eine bewegte Achse für Schritte, Zwischenlagen und
`AnimationFrames`.

## Konventionen

- Einheiten mm, Blatt-y nach unten, Winkel in Grad **im Uhrzeigersinn auf dem Bildschirm** in der Ansicht, in der die
  Gelenkachse senkrecht zur Zeichnung steht (A1 in der Draufsicht, A2/A3/A5 in der Seitenansicht bei A1 = 0).
  Drehachsen (A4, A6 des Knickarms, A6 des Cobots) drehen rechtshändig um die vom Roboter weg zeigende Achse, also im
  Uhrzeigersinn beim Blick vom Roboter zum Werkzeug.
- Weltkoordinaten der Roboter: x nach vorn (in beiden Ansichten nach rechts), y vom Betrachter der Seitenansicht weg,
  z nach oben. Die Seitenansicht blickt entlang +y (Blatt = (x, −z)), die Draufsicht von oben entlang −z
  (Blatt = (x, −y)).
- **Quick Sketch zuerst:** jedes Element ist ohne Parameter einfügbar; freies (auch ungleichmäßiges) Skalieren ändert
  `Size`, nie Parameter. Roboter werden mit **einem einheitlichen Maßstab** in ihre Box eingepasst (Längenverhältnisse
  bleiben exakt); Symbole werden mit ihrer Box gestreckt.
- **Bildausschnitt der Roboter:** die Box zeigt die aktuelle Stellung und jede Stellung der *bewegten Achse*
  (Parameter `motion`) über ihren Bereich, die anderen Achsen wie gesetzt. Zwischenlagen und alle Animationsbilder
  teilen sich daher einen Ausschnitt, und der Sockel bewegt sich nicht, während die bewegte Achse dreht. Ändert sich
  etwas anderes (eine andere Achse, eine Gliedlänge, eine Grenze, die bewegte Achse, der Arbeitsraum), **folgt die Box
  dem Roboter**: Zeichnungsmaßstab und Blattposition des Sockels bleiben, die Boxgröße passt sich an
  (`OnParamChanged` sowie die Aktionen „Grundstellung“, die Achsauswahl, „Arbeitsraum“). Auch ein Ansichtswechsel
  behält den Zeichnungsmaßstab. Der Durchlauf über die Bewegung wird je Parametersatz und Ansicht einmal gerechnet;
  Verschieben, Skalieren und erneutes Zeichnen verwenden das Ergebnis wieder (`ModelRect`).
- Achswerte werden vor dem Zeichnen **auf die Achsgrenzen begrenzt**.
- Linienarten: Körper als mittlere Konturen (0,35 mm) mit heller Füllung (`#eef1f5`, dunkleres Grau für Sockel und
  Motoren), sodass eine Benutzerfüllung den Roboter umfärbt; Schema-Glieder als breite Linien; Zwischenlagen als
  Strich-Zweipunkt-Linie; Achsen als Mittellinien.

## Vorwärtskinematik

Alle Ketten bestehen aus elementaren Transformationen, `T_i = T_(i−1) · Trans(Versatz) · Rot(Achse, θ)` (Drehung
rechtshändig um die lokale Achse, `Frame3.Move` / `Frame3.Turn`), und werden orthogonal projiziert. Körper sind
konvexe Volumen, gezeichnet mit ihrer exakten Silhouette (Kapsel = kugelüberstrichene Strecke; Zylinder, Kegelstümpfe
und Quader = konvexe Hülle der projizierten Punkte), von hinten nach vorn gemalt.

### Knickarmroboter (6-achsig), `robot.arm.articulated`

Parameter (mm): `base` d1 = 500 (Schulterhöhe), `offset` a1 = 150, `upper` a2 = 650, `fore` d4 = 700 (Ellbogen bis
Handmittelpunkt), `wrist` d6 = 120 (Handmittelpunkt bis Flansch); der Ellbogenversatz c3 = 0,15·a2 (Unterarmachse über
der Ellbogenachse) ist fest. Nullstellung: Oberarm senkrecht, Unterarm waagerecht nach vorn.

```
F0 = Rot(−z, j1)
S  = F0 · (a1, 0, d1)                         Schulter (Achse A2 = F0·y)
F2 = [F0 in S] · Rot(y, j2);  E = F2 · (0, 0, a2)     Ellbogen
F3 = [F2 in E] · Rot(y, j3);  W = F3 · (d4, 0, c3)    Handmittelpunkt
F5 = [F3 in W] · Rot(x, j4) · Rot(y, j5)
Flansch = F5 · (d6, 0, 0),  Werkzeugachse = F5·x,  Flansch-Indexmarke dreht mit Rot(x, j6)
```

Prüfungen (Unit-Tests): alles null → Flansch (a1 + d4 + d6, 0, d1 + a2 + c3); j2 = 90 → (a1 + a2 + c3, 0, d1 − d4 − d6);
j1 = 90 → (0, −(a1 + d4 + d6), …), also im Uhrzeigersinn in der Draufsicht; j5 = 90 → Werkzeug senkrecht nach unten;
j4 = j5 = 90 → die Hand schwenkt nach +y.

### Kollaborativer Roboter, `robot.arm.cobot`

`base` d1 = 180, `upper` a2 = 425, `fore` a3 = 390, `wrist` d5 = 110, `flange` d6 = 100; der Oberarm läuft um 0,32·a2
seitlich versetzt neben der Gelenklinie (Gehäuse nebeneinander, in der Draufsicht sichtbar). Kette: `Rot(−z, j1)`,
Schulter bei (0, 0, d1), `Rot(y, j2)`, Ellbogen bei +a2 (z), `Rot(y, j3)`, Handgelenk 1 bei +a3 (x), `Rot(y, j4)`,
Handgelenk 2 bei +d5 (x), `Rot(z, j5)`, Flansch bei +d6 (x), `Rot(x, j6)`. Nullstellung: Flansch bei
(a3 + d5 + d6, 0, d1 + a2).

### SCARA, `robot.arm.scara`

`height` h = 400, `inner` a1 = 325, `outer` a2 = 275, `stroke` = 200. j1, j2 drehen um −z (im Uhrzeigersinn in der
Draufsicht), j3 ist der Pinolenhub (mm, nach unten, 0 … Hub), j4 die Werkzeugdrehung. Flansch =
(a1·cos j1 + a2·cos(j1 + j2), −(a1·sin j1 + a2·sin(j1 + j2)), h − 130·u − j3), u = (a1 + a2)/600.

### Delta-Roboter, `robot.arm.delta`

`height` H = 1000 (Ebene der Grundplatte), `baseRadius` R = 200, `upper` L = 300, `fore` l = 750, `platform` r = 60.
Arm i sitzt bei φ_i = 0°, 120°, 240° (u_i = (cos φ_i, sin φ_i, 0)); θ_i > 0 schwenkt den Arm nach unten (−40° … 90°).
Ellbogen E_i = R·u_i + (0, 0, H) + L·(cos θ_i·u_i − sin θ_i·z). Der Plattformmittelpunkt P erfüllt
|P + r·u_i − E_i| = l für alle drei Arme: er ist der untere Schnittpunkt dreier Kugeln mit Radius l um
C_i = E_i − r·u_i (Trilateration). Schneiden sich die Kugeln nicht, zeichnet der Roboter Grundplatte und Oberarme und
den Hinweis „Pose nicht erreichbar“ / „pose not reachable“. Der Werkzeugflansch liegt 60·u unter P.

### Linear- / Portalroboter, `robot.arm.gantry`

Achsen `x`, `y`, `z` in mm vom Hubanfang (`strokeX` 1200, `strokeY` 800, `strokeZ` 500, `height` 1500); z fährt den
Hub nach unten. Der Flansch bewegt sich exakt um (Δx, Δy, −Δz).

### Planarer Arm 2R / 3R, `robot.arm.planar2r` / `robot.arm.planar3r` (26.11.2026)

Der Lehrbuch-Arm der Kinematik: Gelenk 1 auf einem Sockel der Höhe `base` (150 mm), Glieder `l1` 400, `l2` 300 (3R: `l3`
120, bis zum Flansch) in der senkrechten x-z-Ebene, alle Gelenkachsen entlang y. Winkel im Uhrzeigersinn auf dem
Bildschirm ab der x-Achse (Projektkonvention: ein nach oben zeigendes Glied hat einen negativen Winkel); Standardwerte
A1 −40°, A2 70°, A3 40°, Grenzen ±180° (A1), ±170°. Kette: `Rot(y, j1)`, Glied 1 entlang x, `Rot(y, j2)`, Glied 2,
(`Rot(y, j3)`, Glied 3); der Flansch sitzt am Ende des letzten Glieds mit der Werkzeugachse entlang des Glieds, Werkzeuge,
Wechsler und Sensoren docken also wie bei jedem Roboter an. Gezeichnet als Körper oder kinematisches Schema, mit Griffen
an jedem Gelenk, Zwischenlagen, Beschriftung und Arbeitsraum wie die anderen Roboter.

**Vorwärtskinematik** (Werte `x`, `z`, `φ`, bezogen auf Gelenk 1, z nach oben): Θᵢ = θ₁ + … + θᵢ,
x = Σ Lᵢ·cos Θᵢ, z = −Σ Lᵢ·sin Θᵢ, φ = Θₙ (Richtung des letzten Glieds). Gegen die gezeichnete Stellung bei zufälligen
Winkeln geprüft.

**Rückwärtskinematik** (geschlossene Lösung): ein Ziel (`targetX`, `targetZ` ab Gelenk 1; bei 3R zusätzlich die Richtung
`targetPhi` des letzten Glieds) ergibt die Gelenkwinkel θᵢ,T für die Ellbogenlage `elbow` (oben: θ₂ ≥ 0, der Ellbogen liegt
auf der Gegenuhrzeigerseite der Linie von Gelenk 1 zum Ziel; unten: θ₂ < 0). In Bildschirmkoordinaten (y = −z) mit dem
Handpunkt W = T − L3·(cos φ_T, sin φ_T) bei 3R (W = T bei 2R): cos θ₂ = (x_W² + y_W² − L1² − L2²)/(2·L1·L2),
θ₁ = atan2(y_W, x_W) − atan2(L2·sin θ₂, L1 + L2·cos θ₂), θ₃ = φ_T − θ₁ − θ₂. Die Aktion **„Zum Zielpunkt fahren“**
setzt die Gelenke (die Box folgt, der Sockel bleibt), das Ziel wird in der Seitenansicht als roter Kreis mit Kreuz
gezeichnet (innerhalb der Box), und die Prüfung `robot.ik.reach` warnt, wenn es keine Lösung gibt (|W| außerhalb
|L1 − L2| … L1 + L2; 3R ohne Richtung: nur jenseits von L1 + L2 + L3). Vorwärts- nach Rückwärtskinematik ergibt das Ziel
wieder (für 200 zufällige Stellungen geprüft).

## Arbeitsräume

Eine ebene Zweigliederkette (inneres Glied L1, äußeres Glied L2, Schulterwinkel θ, Ellbogenwinkel φ ab gestreckter
Lage) erreicht den Abstand `ρ(φ) = √(L1² + L2² + 2·L1·L2·cos φ)` in Richtung `α = θ + β(φ)`,
`β(φ) = atan2(L2·sin φ, L1 + L2·cos φ)`. Für jedes |φ| (abgetastet) sind die erreichbaren Richtungen
`[θmin + β, θmax + β]` für jedes Vorzeichen von φ im Ellbogenbereich; die Fläche wird Ring für Ring aufgebaut
(untere Kante, Außenbogen, obere Kante, Innenbogen). Ringe, die rundum erreicht werden, werden mit einer Haarliniennaht
gegenüber der erreichbaren Mitte geschlossen, sodass die Fläche in jedem Host **eine Füllkontur** ist (Löcher lassen
sich in einer einzelnen PowerPoint-Freihandform nicht ausdrücken); die Kontur lässt die Naht aus. Sind beide
Ellbogenrichtungen erlaubt und überlappen ihre Richtungsintervalle nicht (sehr enge Schulterbereiche), wird die Hülle
beider Intervalle gezeichnet – eine Überschätzung.

| Roboter | Seitenansicht | Draufsicht |
|---|---|---|
| Knickarm | Arbeitsbereich des Handmittelpunkts in der Armebene (wie in Datenblattdiagrammen): L1 = a2, L2 = √(d4² + c3²), θ = j2 − 90° (j2 in [`j2min`, `j2max`]), φ = j3 + 90° − atan2(c3, d4) (j3 in [`j3min`, `j3max`]); auf der Seite gezeichnet, auf die der Arm zeigt | Kreisring oder Sektor R_in … R_out über ±`j1lim`, R aus der waagerechten Ausdehnung der Seitenfläche (R_in = 0, wenn sie die Achse kreuzt) |
| Cobot | Bereich des Handgelenks (Achse A4): L1 = a2, L2 = a3, θ = −90° + j2, φ = 90° + j3 (beide Ellbogenrichtungen) | Kreisring/Sektor über ±`j1lim` (Standard 360°: voll) |
| SCARA | Rechteck R_in … R_out × Pinolenhub, auf der Armseite | klassische Zweigliederfläche: L1 = a1, L2 = a2, θ ∈ ±`j1lim`, φ ∈ ±`j2lim` |
| Delta | **konvexe Hülle** der über die Armgrenzen abgetasteten Flanschpositionen (11³ Stichproben) – eine Näherung | ebenso, projiziert |
| Portal | Hubquader des Flansches (exakt) | Hubrechteck (exakt) |
| Planar 2R / 3R | Zweigliederfläche von Glied 1 und 2 über die Gelenkbereiche (2R: Flansch; 3R: Gelenk 3, der Flansch liegt höchstens L3 weiter) | der Streifen der waagerechten Ausdehnung der Seitenfläche, so breit wie das Gehäuse von Gelenk 1 (der Arm bewegt sich in der Ebene der Seitenansicht) |

Standardwerte: Knickarm `j1lim` 170°, A2 −70 … 110°, A3 −80 … 70°; Cobot ±360°, A2 ±110°, A3 ±160°; SCARA ±132°/±145°.
Der Arbeitsraum wird mit dem Parameter `envelope` gezeigt (getönte Fläche mit blauer Kontur) oder als eigenes Element
`robot.reach.envelope` (Knickarm-Parameter, Füllung getönt/schraffiert/keine, Radienangaben „R …“ in mm).

**Entlang einer Linearachse** (`travel` > 0 bei `robot.reach.envelope`): der Bereich, den der Arbeitsraum überstreicht,
wenn der Sockel um 0 … Verfahrweg entlang x fährt, gezeichnet mit seiner äußeren Grenze. Draufsicht: konvexe Hülle der
Fläche an beiden Enden des Verfahrwegs (exakt für den konvexen Sektor der Standardgrenzen; eine Lücke hinter dem Roboter
wird geschlossen). Seitenansicht: Zeile für Zeile vom am weitesten links zum am weitesten rechts erreichbaren Punkt plus
Verfahrweg (innere unerreichbare Taschen werden gefüllt). Der Verfahrweg des Sockels ist als Mittellinie gezeichnet.

## Werte und Prüfungen

Werte der Ingenieurberechnungen (optional; als Text mit Einheit, deutsches oder englisches Zahlenformat):

| Element | Variable | Bedeutung |
|---|---|---|
| Werkzeuge, Werkzeugwechsler, Kraft-Momenten-Sensor, Bildverarbeitungssensor, Werkstück | `mass` m (kg) | Masse des Teils |
| Roboter | `payload` m_max (kg) | Nenntraglast aus dem Datenblatt (kein Standardwert) |
| Roboter | `load` m_L (kg) | Summe der eingetragenen Massen der am Flansch angedockten Werkzeugkette (Flansch → Wechsler → Sensor → Greifer …) und des Werkstücks, dessen Port `grip` am TCP der Kette sitzt; Teile ohne Masse bleiben außen vor |
| Roboter | `reach` R (mm) | aus der Geometrie: größter Abstand des Arbeitsraums in der Draufsicht von der Grundachse (Handmittelpunkt beim Knickarm, Achse A4 beim Cobot, Flansch bei SCARA und Delta; L1 + L2 (+ L3) bei den planaren Armen); beim Portal keiner; ein eingetragener Wert hat Vorrang |
| Roboter | `moment` M_L (N·m) | statisches Lastmoment am Flansch M_L = m_L·g·d [S1] (g = 9,80665 m/s²; auch nach d oder m_L lösbar) |
| Roboter | `momentMax` M_max (N·m), `cog` d (mm) | zulässiges Flanschmoment (Datenblatt, kein Standardwert) und Schwerpunktabstand der Last vom Flansch (eingetragen; ungünstigster Fall: waagerechter Hebelarm) |
| Roboter (nicht die planaren Arme) | `fx`, `fy`, `fz` (mm, nur lesend) | Flanschposition aus der Vorwärtskinematik in Basiskoordinaten (x nach vorn, y, z nach oben; dieselbe Kette, die den Roboter zeichnet) |
| planare Arme | `L1` … `L3`, `θ1` … `θ3` (Gliedlängen und Gelenkwinkel, die eigenen Parameter des Typs), **`x`**, **`z`**, **`φ`** (nur lesend), `x_T`, `z_T`, `φ_T` (Ziel), `θ1,T` … (nur lesend) | Vorwärts- und Rückwärtskinematik, siehe „Planarer Arm 2R / 3R“; Traglast, Last und Moment wandern ins Werte-Panel (die Karte zeigt x, z, φ und R) |
| Parallel- und Dreifingergreifer | **`force`** F_G (N, Datenblatt: Summe der Backenkräfte), **`required`** F_req (N), `mu` μ, `safety` S (Standard 2), `acc` a (m/s², Standard 0), `held` m_W (kg) | Reibschluss: μ·F_G ≥ m_W·(g + a)·S, also F_req = m_W·(g + a)·S/μ (Werkstück hängt zwischen den Backen, Beschleunigung in Richtung der Gewichtskraft); m_W ist mit der Masse des Werkstücks verknüpft, dessen Port `grip` am TCP des Greifers sitzt |
| Vakuumgreifer | **`holding`** F_th (N), **`required`** F_req (N), `cupDia` d (mm), `vacuum` Δp (bar), `cups` n (der Parameter des Typs), `safety`, `acc`, `held` | F_th = Δp·n·π·d²/4 (theoretisch, ohne Dichtverluste; nach Δp oder d lösbar), F_req = m_W·(g + a)·S (Last senkrecht zu den Saugnäpfen angehoben) |

Prüfungen (Warnungen, zweisprachige Meldungen):

- `robot.payload` – m_L > m_max (nur wenn beide bekannt sind). Das Traglastdiagramm im Datenblatt begrenzt zusätzlich den
  Schwerpunktabstand; das wird nicht geprüft.
- `robot.reach` – ein Werkstück (Port `grip`) oder eine TCP-Marke auf derselben Seite und in derselben Ansicht, dem
  nächstgelegenen Roboter (Abstand zum Sockel) zugeordnet, liegt um mehr als die Handlänge (Knickarm: d6; Cobot:
  d5 + d6), die angedockte Werkzeuglänge (Flansch bis TCP der Kette) und 1 % der Arbeitsraumgröße außerhalb des
  gezeichneten Arbeitsraums dieses Roboters. Eine Plausibilitätsprüfung für Skizzen, keine Erreichbarkeitsanalyse
  (Orientierung, Kollisionen und Singularitäten bleiben unberücksichtigt).
- `robot.moment` – M_L > M_max (nur wenn beide bekannt sind) [S1]; dynamische Momente in der Bewegung kommen hinzu.
- `robot.ik.reach` (planare Arme) – das für die Rückwärtskinematik eingegebene Ziel ist nicht erreichbar.
- `robot.grip.force` (Parallel-, Dreifingergreifer) – F_req > F_G.
- `robot.vacuum.force` (Vakuumgreifer) – F_req > F_th.

Die Beziehungen für Greifkraft und Rückwärtskinematik nennen noch keine Quelle: Sie folgen aus der Coulombschen Reibung,
dem Druck über der Saugfläche und dem Kosinussatz; ein Robotik-Lehrbuch (z. B. J. J. Craig, *Introduction to Robotics*;
G. J. Monkman u. a., *Robot Grippers*) ist für das Quellenverzeichnis von engineering-calculations.md (Abschnitt 9)
vorgeschlagen.

## Bibliothekskategorien und Objekttypen

Roboter haben die Ansichten `side` (`IconIds.Side`) und `top` (`IconIds.Top`); SCARA öffnet in der Draufsicht.
Werkzeuge haben `side` und `axial` (in Werkzeugachse, `IconIds.Axial`). Zellen- und Sicherheitssymbole haben `top` und
`side`. Koordinatensystem und TCP-Marke haben eine Zeichnung; Zaun und Bereich sind Punkt-(Polylinien-)Elemente.

| Id | Name (EN / DE) | Ansichten | Anker | Parameter |
|---|---|---|---|---|
| `robot.arm.articulated` | Articulated robot (6-axis) / Knickarmroboter (6-achsig) | side, top | Mount `base`, Mount `flange`, Port `tcp` | `j1`…`j6` (°), `base`, `offset`, `upper`, `fore`, `wrist`, `style`, `envelope`, `labels`, `ghosts`, `motion` (A5), Grenzen `j1lim`, `j2min/max`, `j3min/max` |
| `robot.arm.cobot` | Collaborative robot (cobot) / Kollaborativer Roboter (Cobot) | side, top | ebenso | `j1`…`j6`, `base`, `upper`, `fore`, `wrist`, `flange`, … `motion` (A4), Grenzen |
| `robot.arm.scara` | SCARA robot / SCARA-Roboter | top, side | ebenso | `j1`, `j2` (°), `j3` (mm), `j4`, `height`, `inner`, `outer`, `stroke`, … `motion` (A2), `j1lim`, `j2lim` |
| `robot.arm.delta` | Delta robot (parallel) / Delta-Roboter (Parallelkinematik) | side, top | ebenso (Sockel oben) | `j1`…`j3`, `height`, `baseRadius`, `upper`, `fore`, `platform`, … `motion` (A1) |
| `robot.arm.gantry` | Cartesian / gantry robot / Linear- / Portalroboter | side, top | ebenso | `x`, `y`, `z` (mm), `strokeX/Y/Z`, `height`, … `motion` (X) |
| `robot.arm.planar2r` | Planar arm (2 joints, 2R) / Planarer Arm (2 Gelenke, 2R) | side, top | ebenso | `j1`, `j2` (°), `base`, `l1`, `l2`, … `motion` (A2), `elbow` up/down, `targetX`, `targetZ` |
| `robot.arm.planar3r` | Planar arm (3 joints, 3R) / Planarer Arm (3 Gelenke, 3R) | side, top | ebenso | `j1`…`j3`, `base`, `l1`…`l3`, … `motion` (A2), `elbow`, `targetX`, `targetZ`, `targetPhi` |
| `robot.mobile.agv` | Mobile robot (AGV / AMR) / Mobiler Roboter (FTF / AMR) | top, side | Mounts `deck` (+ Träger-Mount), `scanner1`, `scanner2` | `arrow` |
| `robot.track.linear` | Linear axis (7th axis) / Linearachse (7. Achse) | side, top | Mount `carriage` (+ Träger-Mount), Port `chain` am Schlitten, Schiene `rail` und Mount `floor` (Seitenansicht) | `pos` (0 … 1, 0,25), `ends` |
| `robot.gripper.parallel` | Parallel gripper / Parallelgreifer | side, axial | Mount `flange`, Port `tcp`, Port `air` (Seitenansicht) | `open` (0…1), `arrows` |
| `robot.gripper.vacuum` | Vacuum gripper / Vakuumgreifer (Sauggreifer) | side, axial | Mount `flange`, Port `tcp`, Port `vacuum` (Seitenansicht) | `cups` (1–4) |
| `robot.gripper.magnetic` | Magnetic gripper / Magnetgreifer | side, axial | ebenso | – |
| `robot.gripper.threefinger` | Three-finger gripper / Dreifingergreifer | side, axial | Mount `flange`, Port `tcp`, Port `air` (Seitenansicht) | `open` |
| `robot.tool.torch` | Welding torch / Schweißbrenner | side, axial | Mount `flange`, Port `tcp` an der Drahtspitze | – |
| `robot.tool.spindle` | Spindle (milling / drilling) / Spindel (Fräsen / Bohren) | side, axial | Mount `flange`, Port `tcp` | `arrow` |
| `robot.tool.weldgun` | Welding gun / torch / Schweißzange / Schweißbrenner | side, axial | Mount `flange`, Port `tcp` zwischen den Elektrodenspitzen (Punkt) bzw. an der Drahtspitze (Lichtbogen) | `kind` spot/arc |
| `robot.tool.dispenser` | Adhesive dispenser / Klebedüse (Dosierventil) | side, axial | Mount `flange`, Port `tcp` an der Düsenspitze | `bead` |
| `robot.tool.changer` | Tool changer / Werkzeugwechsler | side, axial | Mount `flange` (Roboterseite, oben), Mount `tool` (Werkzeugseite, unten) | `utility` (Medienmodul) |
| `robot.sensor.ft` | Force-torque sensor / Kraft-Momenten-Sensor | side, axial | Mount `flange` (oben), Mount `tool` (unten) | `label` (F/T) |
| `robot.sensor.vision` | Vision sensor (camera) / Bildverarbeitungssensor (Kamera) | side, axial | Mount `flange`, Port `view` am Ende des Sichtfelds | `angle` (50°), `cone` |
| `robot.frame.coordinate` | Coordinate frame / Koordinatensystem | – | Port `origin` | `kind` world/base/tool/user/object, `axes` xz/xy/yz, `name` |
| `robot.frame.tcp` | Tool centre point (TCP) / Werkzeugarbeitspunkt (TCP) | – | Port `tcp` | `name` |
| `robot.reach.envelope` | Reach envelope (working range) / Arbeitsraum (Reichweite) | side, top | Mount `base` | Knickarm-Geometrie und -Grenzen, `fill`, `labels`, `travel` (mm, 0) |
| `robot.cell.workpiece` | Workpiece / Werkstück | top, side | Port `grip` (+ `bottom` in der Seitenansicht) | `shape` box/cylinder |
| `robot.cell.conveyor` | Belt conveyor / Gurtförderer (Förderband) | top, side | Ports `in`, `out`, Schiene `belt` (+ Mount `floor`) | `dir`, `arrow`, `legs` |
| `robot.cell.pallet` | Pallet / Palette | top, side | Port `load` (+ Schiene `deck`, Mount `floor`) | – |
| `robot.cell.pedestal` | Robot pedestal / Robotersockel | side, top | Mount `top` (+ `floor`) | – |
| `robot.cable.dragchain` | Energy chain (drag chain) / Energiekette (Schleppkette) | Punkte | ihre Enden (docken wie Linienenden an) | `radius` (4), `width` (2,4), `pitch` (2,4) (Blatt-mm) |
| `robot.safety.fence` | Safety fence / Schutzzaun | Punkte | Schienen entlang jedes Abschnitts | `closed`, `panel` (Blatt-mm), `mesh` |
| `robot.safety.door` | Safety fence door / Schutztür (Schutzzaun) | top, side | Ports `hinge`, `latch` | `kind` hinged/sliding |
| `robot.safety.curtain` | Safety light curtain / Sicherheits-Lichtvorhang | top, side | Ports `emitter`, `receiver` | `beams`, `field` |
| `robot.safety.scanner` | Safety laser scanner / Sicherheits-Laserscanner | top, side | Mount `body` | `shape` sector/rect, `angle` (270°), `ratio` (0,55), `labels` |
| `robot.safety.zone` | Safety zone / Sicherheitsbereich | Punkte (geschlossen) | Kantenmitten | `kind` hazard/protective/warning/restricted/collaborative, `fill`, `label` |
| `robot.safety.estop` | Emergency stop button / Not-Halt-Taster | top, side | Mount `mount` | – |

Bibliothek (`robot.robots`, `robot.tools`, `robot.frames`, `robot.cell`, `robot.safety`): ein Eintrag je Typ (Id = Typ-Id)
und jeder Roboter in seiner zweiten Ansicht (`<id>.top` / `<id>.side`), Knickarm mit Arbeitsraum (Seite und Draufsicht),
Knickarm und Cobot als kinematisches Schema mit Beschriftung, SCARA mit Arbeitsraum, geschlossener Parallelgreifer,
Vakuumgreifer mit 4 Saugnäpfen, zylindrisches Werkstück, geschlossener Zaun, Schiebetür, Scanner mit rechteckigen
Feldern, Bereiche (Warnfeld, Schutzfeld, eingeschränkter Raum, Kollaborationsraum), Werkzeug- und Weltkoordinatensystem,
Arbeitsraum in der Draufsicht, Klebedüse mit Kleberaupe, Linearachse in der Draufsicht, Arbeitsraum entlang einer
Linearachse (Draufsicht, `travel` 2000 mm), planare Arme 2R und 3R als kinematisches Schema mit Beschriftung und der
2R-Arm mit seinem Arbeitsraum. Suchbegriffe in beiden Sprachen (roboter, knickarm, greifer, sauggreifer, schutzzaun,
lichtvorhang, arbeitsraum, reichweite, ftf, not-halt, linearachse, werkzeugwechsler, kraft-momenten-sensor, kamera,
schweißzange, klebedüse, energiekette, …).

## Anker (Andocken)

- Robotersockel: **Mount** `base` (Fuß auf dem Boden; beim Delta oben auf der Grundplatte). Er rastet auf dem Mount
  `top` des Robotersockels, dem Mount `deck` des mobilen Roboters (mobiler Manipulator, z. B. Cobot auf FTF) oder dem
  Mount `carriage` der Linearachse ein (siehe „Roboter auf Trägern“ unten).
- Roboterflansch: **Mount** `flange` – der eigene Mount `flange` eines Greifers oder Werkzeugs rastet dort ein (Mount
  auf Mount); dazu **Port** `tcp` am selben Punkt für TCP-Marken und Koordinatensysteme (Port auf Port). Seit
  25.11.2026 ist der Flansch-Mount entlang der Werkzeugachse **gerichtet** (`Anchor.Directed`, wo die Achse in der
  Ansicht sichtbar ist), und die Mounts der Werkzeuge zeigen zum Roboter zurück: Der Flansch bietet ein „+“ (Anbau-Port
  `mount.flange`) mit den Greifern und Werkzeugen, das gewählte wird **zur Werkzeugachse gedreht** auf den Flansch
  gesetzt (in PowerPoint geprüft, Szenario `robot-tool`). Ein auf den Flansch gezogenes Werkzeug rastet nur in der Lage
  ein. Das Werkzeug wird so skaliert, dass seine Flanschplatte zum Roboterflansch passt (beide Flächen geben ihren
  Radius an), und ein am Flansch angedocktes Werkzeug **folgt**, wenn sich ein Gelenk dreht oder der Roboter bewegt
  wird (`Coupling.Propagate` dreht und verschiebt an einem gerichteten Mount angedockte Teile; in PowerPoint geprüft:
  A5 + 15° dreht den Greifer am Flansch von −30° auf −15°). Die Verbindung hat ein Schloss: Ein Klick löst das
  Werkzeug, sodass es beim Verschieben des Roboters stehen bleibt (Szenario `mount-lock-cycle`). Solange
  sich beide noch berühren, koppelt ein weiterer Klick sie wieder.
- **Werkzeugkette** (seit 26.11.2026): Werkzeugwechsler und Kraft-Momenten-Sensoren sitzen zwischen Flansch und
  Werkzeug. Ihr Mount `flange` (oben, zum Roboter gerichtet) dockt am Roboterflansch oder an der Werkzeugseite eines
  anderen Teils an; ihr Mount `tool` (unten, zum Werkzeug gerichtet) nimmt das nächste Teil auf. Jeder bietet ein „+“
  (Anbau-Port `mount.tool`) mit Greifern, Werkzeugen, Sensoren und Wechslern; Arm → Werkzeugwechsler →
  Kraft-Momenten-Sensor → Greifer entsteht also mit drei Klicks, jedes Teil zur Werkzeugachse gedreht und auf den
  Roboterflansch skaliert (alle Flanschplatten haben dieselbe Entwurfsbreite). Die ganze Kette folgt, wenn sich ein
  Gelenk dreht (der gerichtete Mount jedes Teils sitzt dem vorigen gegenüber). Seit 26.11.2026 ist die Verträglichkeit
  Daten: Der Flansch-Mount jedes werkzeugseitigen Teils (Greifer, Werkzeuge, Sensoren, Wechsler) **akzeptiert** die Id
  `tool` (`Anchor.Accepts`); „+“ und Fangen docken es daher am Roboterflansch (`flange`) wie an einer Werkzeugseite
  (`tool`) an, und jedes Teil behält eindeutige Mount-Ids (`flange`, bei Wechslern und Sensoren dazu `tool`). Ein
  Wechsler an der Werkzeugseite eines anderen Wechslers dockt mit seinem Flansch an (dem Mount, der `tool` akzeptiert),
  nicht mit seiner eigenen Werkzeugseite. Beim Ziehen eines Teils hat eine passende, ihm zugewandte Fläche (gleiche oder
  akzeptierte Id) Vorrang vor anderen Mounts in der Nähe.
- Werkzeuge: Port `tcp` am Greifpunkt / an der Drahtspitze / an der Werkzeugspitze; der Port `tcp` der TCP-Marke rastet
  dort ein, ebenso der Port `grip` eines Werkstücks (das Werkstück gilt als gegriffen: seine Masse zählt zur Last des
  Roboters).
- **Roboter auf Trägern:** bodenstehende Roboter (Knickarm, Cobot, SCARA) haben neben dem Mount `base` einen gerichteten
  Mount ohne Id am Sockel (nach unten); das Deck des mobilen Roboters und der Schlitten der Linearachse haben einen
  passenden (nach oben). Ein Roboter, dessen Sockel auf dem Deck oder dem Schlitten einrastet (Mount auf Mount), fährt
  daher mit, wenn der mobile Roboter fährt oder dreht oder der Schlitten verfährt (`pos`, auch über seinen Griff), und
  – wie bei Werkzeugen am Flansch – folgt der Träger, wenn der angedockte Roboter verschoben wird. Ohne Id bieten diese
  Mounts kein „+“.
- Linearachse: Port `chain` am Schlitten und Schiene `rail` entlang der Schienenoberseite für die Enden einer
  Energiekette; ein angedocktes Kettenende folgt dem Schlitten (Anheftung mit der Anker-Id).
- Zaun: Schienen entlang jedes Abschnitts; die Ports `hinge`/`latch` der Tür und die Ports des Lichtvorhangs docken
  beliebig darauf an.
- Förderband: Schiene `belt` entlang der Gurtoberfläche (Werkstück-Ports docken beliebig darauf an).
- **Druckluft und Vakuum** (26.11.2026): Parallel- und Dreifingergreifer haben einen Port `air` an einem kleinen
  Anschluss seitlich am Gehäuse, der Vakuumgreifer einen Port `vacuum` an seinem Schlauchstutzen (Seitenansicht). Es sind
  Medienanschlüsse (`Connection`, Medium `fluid.pneumatic`, Verbinder `fluid.line`): „+“ dort beginnt eine Fluidtechnik-
  Leitung des Fluidmoduls, und Leitungen und Ports dieses Moduls (`fluid`) sowie die Druckluft der Anlage
  (`air.compressed`, gleichwertig zu `fluid.pneumatic`) passen; ein 5/2-Wegeventil des Fluidmoduls versorgt so einen
  pneumatischen Greifer am Roboter.

## Kontextaktionen

Roboter: `A… +15°` / `A… −15°` (50 mm bei Linearachsen) an der bewegten Achse, Achse ▾ (Auswahl der
bewegten Achse), „Grundstellung“, „Zwischenlagen“ (0 ↔ 4, über den Bereich der bewegten Achse), „Arbeitsraum“,
Darstellung Körperkontur ↔ kinematisches Schema (Options-Piktogramme detailliert/Schema), „Achsbeschriftung“
(J1… / A1… je nach UI-Sprache, zusammenfallende Achsen teilen sich eine Beschriftung „A5/A6“); planare Arme zusätzlich „Zum Zielpunkt fahren“ (aktiv, wenn ein erreichbares Ziel
eingetragen ist) und Ellbogen ▾ (oben/unten). Greifer:
öffnen/schließen, Hubpfeile, mehr/weniger Saugnäpfe. Werkzeugwechsler: Medienmodul; Kraft-Momenten-Sensor:
Beschriftung F/T; Bildverarbeitungssensor: Sichtfeld; Schweißzange: Verfahren ▾ (Punktschweißzange /
Lichtbogen-Schweißbrenner); Klebedüse: Kleberaupe; Linearachse: Endlagen (Strich-Zweipunkt-Linien). Übrige: Art ▾ / Form ▾ / Achsen ▾ (Auswahlen), Schalter für Namen, Pfeile,
Gitterband, Feldtönung, geschlossenen Zaun, Förderrichtung umkehren.

## Griffe (Ziehgriffe)

`DragHandles` / `MoveHandle` (Hosts zeichnen sie als blaue Griffe; interaction-ux.md Abschnitt 4):

| Element | Schlüssel | Bewegung | Parameter | Raster |
|---|---|---|---|---|
| Roboter: Drehachse, deren Achse zum Betrachter zeigt (Seitenansicht: Schulter, Ellbogen, Hand schwenken; Draufsicht: Grundachse, SCARA-Arme) | `joint.j1` … | frei; die Achse dreht sich um ihre Achse zum Zeiger hin (an der projizierten Stellung, daher auch bei geneigten Achsen) | `j1` … | 1°, in die Achsgrenzen umgerechnet und begrenzt |
| Roboter: Linearachse, die sich quer zur Blickrichtung bewegt (Portal X/Y/Z, SCARA-Pinole in der Seitenansicht) | `joint.x`, `joint.j3` … | längs der projizierten Achse | `x`, `y`, `z`, `j3` | 5 mm, auf den Hub begrenzt |
| Parallel- und Dreifingergreifer (Seiten- und Axialansicht) | `open` | längs des Backenhubs | `open` | 5 %, 0 … 1 |
| Linearachse (Seiten- und Draufsicht) | `pos` | längs der Schiene („Schlittenposition: 25 %“ / „Carriage position: 25 %“) | `pos` | 5 %, 0 … 1 |

Der Griff sitzt am ersten Punkt weiter unten in der Kette, der sich mit der Achse bewegt (nächste Achse, sonst der
Flansch); Ziehen fühlt sich an, als nähme man den Arm an diesem Punkt. Achsen, deren Bewegung in der Ansicht nicht zu
sehen ist, haben keinen Griff (Grundachse in der Seitenansicht, Unterarm- und Flanschdrehung); zusammenfallende Griffe
(eine Hand von vorn) behalten den der ersten Achse. Beschriftungen: „Gelenkwinkel A2: 15°“ / „Joint angle J2: 15°“,
„Achsstellung X: 600 mm“ / „Axis position X: 600 mm“, „Greiferöffnung: 60 %“ / „Gripper opening: 60 %“. Ziehen an einer
Achse behält wie die Achsschritte den Zeichenmaßstab und den Sockel auf der Seite (`KeepScale`).

## Host-Hinweise

Alle Ausgaben nutzen native Primitive (Polygone, Polylinien, Rechtecke, Ellipsen, kubische Pfade, Text). Arbeitsräume
und Bereiche sind einzelne geschlossene Konturen (Löcher überbrückt), PowerPoint zeichnet sie als eine Freihandform;
Schraffuren nutzen das Schraffurmuster aus Core. Ein Vektorbild ist nicht nötig. Das Verhalten „Box folgt dem Roboter“
wirkt über `OnParamChanged` (Hosts, die Parameter über `Registry.SetParam` setzen) und die eigenen Aktionen des Moduls.
`AnimationFrames` fährt die bewegte Achse vom aktuellen Wert zu einer Grenze, zur anderen und zurück (erstes Bild = das
Objekt selbst, gleiche Box).

## Tests und Galerie

`tests/InventaSketch.Modules.Robotics.Tests`: Registrierung und Id-Konvention, zweisprachige Namen/Parameter/Aktionen,
Ansichts-Piktogramme, alle Parameter optional, Bibliothekseinträge lösen auf, Suche in beiden Sprachen; jeder
Bibliothekseintrag in jeder Ansicht in beiden Sprachen innerhalb seiner Box (auch gestreckt, gestaucht, jede
Auswahl/jeder Schalter/jedes Zahlenextrem, zufällige Achswerte jenseits der Grenzen); Skalieren ändert nur `Size`;
Vorwärtskinematik aller Roboter bei bekannten Winkeln, Schleifenschluss des Delta bei zufälligen Winkeln, Begrenzung
der Achswerte; Arbeitsraumradien aus den Gliedlängen (Zweigliederkette, Knickarm, SCARA, Portal, Kreisring); der
Ausschnitt enthält jede Stellung der bewegten Achse; Maßstab und Sockel bleiben bei Parameteränderungen und
Ansichtswechseln; Animationsbilder teilen die Box; Zwischenlagen sind Strich-Zweipunkt-Gruppen; Aktionen; Zaunpfosten
und Bereichsfüllungen; die Werkzeugkette Arm → Werkzeugwechsler → Kraft-Momenten-Sensor → Greifer per „+“, eindeutige
Mount-Ids, die Kette folgt einem Gelenk, Kette und gegriffenes Werkstück werden der Reihe nach gefunden; ein Cobot rastet
auf dem mobilen Roboter ein und fährt mit, ein Roboter fährt auf dem Schlitten der Linearachse mit, ein Energiekettenende
folgt dem Schlitten, Biegeradius der Energiekette, überstrichener Arbeitsraum; Lastsumme, Traglast- und
Reichweitenprüfung, Reichweite aus der Geometrie oder eingetragen, Zuordnung zum nächsten Roboter, JSON-Rundlauf von
Massen und Schlittenposition (`ToolChainTests`, `ValueTests`); Flanschposition jedes Roboters aus seiner Stellung,
Lastmoment und Prüfung, planare Vorwärtskinematik gegen die gezeichnete Stellung, Rückwärtskinematik als Umkehrung der
Vorwärtskinematik (200 zufällige Stellungen, beide Ellbogenlagen, 2R und 3R), „Zum Zielpunkt fahren“ setzt den Flansch
auf das Ziel, unerreichbare Ziele, Greifkräfte bei Reibschluss und Vakuum mit verknüpfter Werkstückmasse, Druckluft- und
Vakuumports mit ihrem Medium (`RoundSevenTests`). Der Galerietest schreibt `gallery/*.html` (jeder Typ in jeder Ansicht, gestreckt,
Schema-/Arbeitsraum-/Zwischenlagen-Varianten, Vorlagen, Stellungsfolgen, Animationsbilder und eine Beispielzelle).
