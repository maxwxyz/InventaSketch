using System.Collections.Generic;
using System.Linq;

namespace InventaSketch.Core
{
    /// <summary>One equation available for the selection with its localized name, symbols and bibliographic reference.</summary>
    public sealed record RelationCitation(string Id, string Name, string Formula, string Source, string Citation);

    /// <summary>
    /// The sources the value relations and checks cite ("S7", section 9 of docs/en/design/engineering-calculations.md):
    /// standards by number and title, textbooks by author and title. Generated from that section (EN and DE); keep both in
    /// sync. Standard texts and tables are never reproduced.
    /// </summary>
    public static class ValueSources
    {
        private static readonly Dictionary<string, I18nText> Entries = new()
        {
            ["S1"] = new("BIPM: The International System of Units (SI), 9th edition, 2019.", "BIPM: The International System of Units (SI), 9. Auflage, 2019."),
            ["S2"] = new("ISO 80000 / IEC 80000 Quantities and units (parts 1 general, 3 space and time, 4 mechanics, 5 thermodynamics, 6 electromagnetism).", "ISO 80000 / IEC 80000 Größen und Einheiten (Teile 1 Allgemeines, 3 Raum und Zeit, 4 Mechanik, 5 Thermodynamik, 6 Elektromagnetismus)."),
            ["S3"] = new("IEC 60027-1 Letter symbols to be used in electrical technology – Part 1: General.", "IEC 60027-1 Formelzeichen für die Elektrotechnik – Teil 1: Allgemeines."),
            ["S4"] = new("IEC 60062 Marking codes for resistors and capacitors (letter code with the letter as decimal marker).", "IEC 60062 Kennzeichnung von Widerständen und Kondensatoren (Buchstabencode mit dem Buchstaben als Dezimalzeichen)."),
            ["S5"] = new("IEC 60063 Preferred number series for resistors and capacitors (E series; not copied, section 1.3).", "IEC 60063 Vorzugsreihen für Widerstände und Kondensatoren (E-Reihen; nicht übernommen, Abschnitt 1.3)."),
            ["S6"] = new("IEC 60050 International Electrotechnical Vocabulary (Electropedia), terms for power and power factor.", "IEC 60050 Internationales Elektrotechnisches Wörterbuch (Electropedia), Begriffe zu Leistung und Leistungsfaktor."),
            ["S7"] = new("Textbooks of electrical engineering and electronics: G. Hagmann, Grundlagen der Elektrotechnik (AULA); P. Horowitz, W. Hill, The Art of Electronics, 3rd ed. (Cambridge University Press, 2015); U. Tietze, Ch. Schenk, E. Gamm, Halbleiter-Schaltungstechnik (Springer Vieweg).", "Lehrbücher der Elektrotechnik und Elektronik: G. Hagmann, Grundlagen der Elektrotechnik (AULA); P. Horowitz, W. Hill, The Art of Electronics, 3. Aufl. (Cambridge University Press, 2015); U. Tietze, Ch. Schenk, E. Gamm, Halbleiter-Schaltungstechnik (Springer Vieweg)."),
            ["S8"] = new("IEC 60364-5-52 Low-voltage electrical installations – Part 5-52: Selection and erection of electrical equipment – Wiring systems (consolidated Ed. 3.1, 2024; clause 525 voltage drop, Annex G informative); DIN VDE 0100-520.", "IEC 60364-5-52 Errichten von Niederspannungsanlagen – Teil 5-52: Auswahl und Errichtung elektrischer Betriebsmittel – Kabel- und Leitungsanlagen (konsolidierte Ausg. 3.1, 2024; Abschnitt 525 Spannungsfall, Anhang G informativ); DIN VDE 0100-520."),
            ["S9"] = new("IEC 60364-4-43:2023 Protection for safety – Protection against overcurrent (coordination of conductors and protective devices); DIN VDE 0100-430.", "IEC 60364-4-43:2023 Schutzmaßnahmen – Schutz bei Überstrom (Koordination von Leitern und Schutzeinrichtungen); DIN VDE 0100-430."),
            ["S10"] = new("IEC 60364-4-41 Protection for safety – Protection against electric shock (additional protection by RCDs); DIN VDE 0100-410.", "IEC 60364-4-41 Schutzmaßnahmen – Schutz gegen elektrischen Schlag (zusätzlicher Schutz durch Fehlerstrom-Schutzeinrichtungen); DIN VDE 0100-410."),
            ["S11"] = new("IEC 60898-1 (circuit-breakers for household installations), IEC 60269-1 (low-voltage fuses), IEC 61008-1 / IEC 61009-1 (RCCBs / RCBOs).", "IEC 60898-1 (Leitungsschutzschalter für Hausinstallationen), IEC 60269-1 (Niederspannungssicherungen), IEC 61008-1 / IEC 61009-1 (RCCB / RCBO)."),
            ["S12"] = new("IEC 60228 Conductors of insulated cables; IEC 60028 International standard of resistance for copper; IEC 60889 (hard-drawn aluminium wire).", "IEC 60228 Leiter für Kabel und isolierte Leitungen; IEC 60028 Internationaler Normwert für den Widerstand von Kupfer; IEC 60889 (hartgezogener Aluminiumdraht)."),
            ["S13"] = new("IEC 60038 IEC standard voltages.", "IEC 60038 IEC-Normspannungen."),
            ["S14"] = new("IEC 60034-1 Rotating electrical machines – Rating and performance; IEC 60034-30-1 (efficiency classes).", "IEC 60034-1 Drehende elektrische Maschinen – Bemessung und Betriebsverhalten; IEC 60034-30-1 (Wirkungsgradklassen)."),
            ["S15"] = new("R. Fischer, Elektrische Maschinen (Hanser); A. Hughes, B. Drury, Electric Motors and Drives, 5th ed. (Newnes, 2019).", "R. Fischer, Elektrische Maschinen (Hanser); A. Hughes, B. Drury, Electric Motors and Drives, 5. Aufl. (Newnes, 2019)."),
            ["S16"] = new("ISO 21771 (cylindrical involute gears and gear pairs – concepts and geometry); ISO 54 (modules); ISO 53 (basic rack); DIN 3960.", "ISO 21771 (Stirnräder und Stirnradpaare mit Evolventenverzahnung – Begriffe und Geometrie); ISO 54 (Moduln); ISO 53 (Bezugsprofil); DIN 3960."),
            ["S17"] = new("ISO 6336 (load capacity of spur and helical gears) – named as out of scope.", "ISO 6336 (Tragfähigkeitsberechnung von Stirnrädern) – genannt als nicht im Umfang."),
            ["S18"] = new("Roloff/Matek, Maschinenelemente (Springer Vieweg); Niemann, Winter, Höhn, Maschinenelemente (Springer); K.-H. Decker, Maschinenelemente (Hanser).", "Roloff/Matek, Maschinenelemente (Springer Vieweg); Niemann, Winter, Höhn, Maschinenelemente (Springer); K.-H. Decker, Maschinenelemente (Hanser)."),
            ["S19"] = new("ISO 281:2007 Rolling bearings – Dynamic load ratings and rating life.", "ISO 281:2007 Wälzlager – Dynamische Tragzahlen und nominelle Lebensdauer."),
            ["S20"] = new("ISO 5292 (V-belts and V-ribbed belts – calculation of power ratings); ISO 606 (short-pitch transmission roller chains and sprockets); ISO 10823 (guidance on the selection of roller chain drives).", "ISO 5292 (Keil- und Keilrippenriemen – Berechnung der Nennleistung); ISO 606 (Kurzgliedrige Präzisions-Rollenketten und Kettenräder); ISO 10823 (Leitfaden zur Auswahl von Rollenkettentrieben)."),
            ["S21"] = new("EN 13906-1/-2/-3 Cylindrical helical springs made from round wire and bar – Calculation and design.", "EN 13906-1/-2/-3 Zylindrische Schraubenfedern aus runden Drähten und Stäben – Berechnung und Konstruktion."),
            ["S22"] = new("DIN 743 Calculation of load capacity of shafts and axles – out of scope.", "DIN 743 Tragfähigkeitsberechnung von Wellen und Achsen – nicht im Umfang."),
            ["S23"] = new("ISO 3408 (ball screws).", "ISO 3408 (Kugelgewindetriebe)."),
            ["S24"] = new("H. Kerle, B. Corves, M. Hüsing, Getriebetechnik (Springer Vieweg); J. J. Uicker, G. R. Pennock, J. E. Shigley, Theory of Machines and Mechanisms (Oxford University Press).", "H. Kerle, B. Corves, M. Hüsing, Getriebetechnik (Springer Vieweg); J. J. Uicker, G. R. Pennock, J. E. Shigley, Theory of Machines and Mechanisms (Oxford University Press)."),
            ["S25"] = new("ISO 1219-1 (graphical symbols); ISO 4413 (hydraulic fluid power – general rules and safety requirements); ISO 4414 (pneumatics); ISO 3320 (cylinder bores and rod diameters – named, not copied); ISO 6358 (pneumatic flow-rate characteristics).", "ISO 1219-1 (Schaltzeichen); ISO 4413 (Hydraulik – allgemeine Regeln und sicherheitstechnische Anforderungen); ISO 4414 (Pneumatik); ISO 3320 (Zylinderbohrungen und Kolbenstangendurchmesser – genannt, nicht übernommen); ISO 6358 (pneumatische Durchflusskennwerte)."),
            ["S26"] = new("D. Will, N. Gebhardt, Hydraulik – Grundlagen, Komponenten, Systeme (Springer Vieweg); Bosch Rexroth, The Hydraulic Trainer, Vol. 1.", "D. Will, N. Gebhardt, Hydraulik – Grundlagen, Komponenten, Systeme (Springer Vieweg); Bosch Rexroth, Der Hydraulik-Trainer, Band 1."),
            ["S27"] = new("F. M. White, Fluid Mechanics (McGraw-Hill); C. F. Colebrook (1939), J. Inst. Civil Eng. 11; L. F. Moody (1944), Trans. ASME 66.", "F. M. White, Fluid Mechanics (McGraw-Hill); C. F. Colebrook (1939), J. Inst. Civil Eng. 11; L. F. Moody (1944), Trans. ASME 66."),
            ["S28"] = new("J. F. Gülich, Centrifugal Pumps (Springer); ISO 9906 (rotodynamic pumps – hydraulic performance acceptance tests).", "J. F. Gülich, Kreiselpumpen (Springer); ISO 9906 (Kreiselpumpen – hydraulische Abnahmeprüfungen)."),
            ["S29"] = new("VDI e.V. (ed.), VDI Heat Atlas / VDI-Wärmeatlas (Springer); F. P. Incropera et al., Fundamentals of Heat and Mass Transfer (Wiley).", "VDI e. V. (Hrsg.), VDI-Wärmeatlas (Springer); F. P. Incropera u. a., Fundamentals of Heat and Mass Transfer (Wiley)."),
            ["S30"] = new("Recknagel, Sprenger, Albers, Taschenbuch für Heizung + Klimatechnik (current edition) – handbook values for velocities and air heat flow.", "Recknagel, Sprenger, Albers, Taschenbuch für Heizung + Klimatechnik (aktuelle Ausgabe) – Handbuchwerte für Geschwindigkeiten und Wärmestrom Luft."),
            ["S31"] = new("EN 12831-1:2017 (design heat load, space heating load; revision prEN 12831-1:2025 in progress); EN 442-2 (radiators – test methods and rating); EN 16798-1 / EN 16798-3 (ventilation); DIN 1946-6 (residential ventilation); DIN 1988-300 / EN 806-3 (drinking water pipe sizing).", "EN 12831-1:2017 (Norm-Heizlast, Raumheizlast; Überarbeitung prEN 12831-1:2025 in Arbeit); EN 442-2 (Raumheizkörper – Prüfverfahren und Leistungsangabe); EN 16798-1 / EN 16798-3 (Lüftung); DIN 1946-6 (Wohnungslüftung); DIN 1988-300 / EN 806-3 (Rohrweitenermittlung Trinkwasser)."),
            ["S32"] = new("EN 14511 and EN 14825 (heat pumps – rating, seasonal performance).", "EN 14511 und EN 14825 (Wärmepumpen – Leistungsangabe, saisonale Effizienz)."),
            ["S33"] = new("IEC 60904-3 (reference spectral irradiance, STC); IEC 60891:2021 (temperature and irradiance corrections of I–V characteristics); IEC 61215-2 (NMOT); EN 50380 (datasheet information of PV modules); IEC 62548-1:2023 (PV arrays – design requirements, operating temperature); IEC 61724-1 (PV system performance, performance ratio); EN 50530 (inverter efficiency).", "IEC 60904-3 (spektrale Bezugsbestrahlungsstärke, STC); IEC 60891:2021 (Temperatur- und Einstrahlungskorrektur gemessener I-U-Kennlinien); IEC 61215-2 (NMOT); EN 50380 (Datenblattangaben für PV-Module); IEC 62548-1:2023 (PV-Generatoren – Auslegungsanforderungen, Betriebstemperatur); IEC 61724-1 (Leistungsverhalten von PV-Anlagen, Performance Ratio); EN 50530 (Wirkungsgrad von Wechselrichtern)."),
            ["S34"] = new("K. Mertens, Photovoltaics: Fundamentals, Technology and Practice (Wiley); H. Häberlin, Photovoltaics: System Design and Practice (Wiley, 2012); W. De Soto, S. A. Klein, W. A. Beckman (2006), \"Improvement and validation of a model for photovoltaic array performance\", Solar Energy 80, 78–88; M. G. Villalva, J. R. Gazoli, E. R. Filho (2009), \"Comprehensive approach to modeling and simulation of photovoltaic arrays\", IEEE Trans. Power Electronics 24(5).", "K. Mertens, Photovoltaik: Lehrbuch zu Grundlagen, Technologie und Praxis (Hanser; engl. Wiley); H. Häberlin, Photovoltaics: System Design and Practice (Wiley, 2012); W. De Soto, S. A. Klein, W. A. Beckman (2006), „Improvement and validation of a model for photovoltaic array performance\", Solar Energy 80, 78–88; M. G. Villalva, J. R. Gazoli, E. R. Filho (2009), „Comprehensive approach to modeling and simulation of photovoltaic arrays\", IEEE Trans. Power Electronics 24(5)."),
            ["S35"] = new("IEC 61434 (designation of current in secondary cell standards, I_t = C_n/1 h); Linden's Handbook of Batteries (McGraw-Hill).", "IEC 61434 (Angabe von Strömen in Normen für Sekundärzellen, I_t = C_n/1 h); Linden's Handbook of Batteries (McGraw-Hill)."),
            ["S36"] = new("E. Hau, Wind Turbines (Springer); A. Betz (1920), maximum power coefficient 16/27.", "E. Hau, Windkraftanlagen (Springer); A. Betz (1920), höchster Leistungsbeiwert 16/27."),
            ["S37"] = new("G. L. Steele, G. J. Sussman (1980), \"Constraints – a language for expressing almost-hierarchical descriptions\", Artificial Intelligence 14; H. Abelson, G. J. Sussman, Structure and Interpretation of Computer Programs, 2nd ed., section 3.3.5 \"Propagation of constraints\"; R. E. Moore, Interval Analysis (1966).", "G. L. Steele, G. J. Sussman (1980), „Constraints – a language for expressing almost-hierarchical descriptions\", Artificial Intelligence 14; H. Abelson, G. J. Sussman, Structure and Interpretation of Computer Programs, 2. Aufl., Abschnitt 3.3.5 „Propagation of constraints\"; R. E. Moore, Interval Analysis (1966)."),
            ["S38"] = new("D. C. Karnopp, D. L. Margolis, R. C. Rosenberg, System Dynamics: Modeling, Simulation, and Control of Mechatronic Systems (Wiley) – power variables (effort × flow) across domains.", "D. C. Karnopp, D. L. Margolis, R. C. Rosenberg, System Dynamics: Modeling, Simulation, and Control of Mechatronic Systems (Wiley) – Leistungsgrößen (Potenzial × Fluss) über Domänen hinweg."),
            ["S39"] = new("H. W. Müller, Die Umlaufgetriebe (Springer) – Willis equation and planetary assembly conditions.", "H. W. Müller, Die Umlaufgetriebe (Springer) – Willis-Gleichung und Montagebedingungen von Planetengetrieben."),
            ["S40"] = new("Textbooks of technical thermodynamics: H. D. Baehr, S. Kabelac, Thermodynamik – Grundlagen und technische Anwendungen (Springer Vieweg); Y. A. Çengel, M. A. Boles, Thermodynamics: An Engineering Approach (McGraw-Hill) – ideal gas, isentropic change of state, compressors and turbines.", "Lehrbücher der technischen Thermodynamik: H. D. Baehr, S. Kabelac, Thermodynamik – Grundlagen und technische Anwendungen (Springer Vieweg); Y. A. Çengel, M. A. Boles, Thermodynamics: An Engineering Approach (McGraw-Hill) – ideales Gas, isentrope Zustandsänderung, Verdichter und Turbinen."),
            ["S41"] = new("Optics textbooks: E. Hecht, Optics (Pearson); F. L. Pedrotti, L. M. Pedrotti, L. S. Pedrotti, Introduction to Optics (Cambridge University Press) – thin lens and lensmaker's equations, magnification, two-lens systems and principal planes, spherical mirrors, prism minimum deviation and dispersion, diffraction gratings, irradiance, Fresnel equations.", "Lehrbücher der Optik: E. Hecht, Optik (De Gruyter); F. L. Pedrotti, L. M. Pedrotti, L. S. Pedrotti, Introduction to Optics (Cambridge University Press) – Linsengleichung und Linsenschleiferformel, Abbildungsmaßstab, Zwei-Linsen-Systeme und Hauptebenen, Kugelspiegel, minimale Ablenkung und Dispersion am Prisma, Beugungsgitter, Bestrahlungsstärke, Fresnel-Gleichungen."),
            ["S42"] = new("E. Neufert, Bauentwurfslehre (Springer Vieweg); F. Blondel, Cours d'architecture (1675) – step rule 2h + g ≈ 63 cm for stairs.", "E. Neufert, Bauentwurfslehre (Springer Vieweg); F. Blondel, Cours d'architecture (1675) – Schrittmaßregel 2s + a ≈ 63 cm für Treppen."),
            ["S43"] = new("I. N. Bronstein, K. A. Semendjajew et al., Taschenbuch der Mathematik (Europa-Lehrmittel) – plane trigonometry: laws of sines and cosines, triangle area.", "I. N. Bronstein, K. A. Semendjajew u. a., Taschenbuch der Mathematik (Europa-Lehrmittel) – ebene Trigonometrie: Sinus- und Kosinussatz, Dreiecksfläche."),
            ["S44"] = new("J. J. Craig, Introduction to Robotics: Mechanics and Control (Pearson); G. J. Monkman, S. Hesse, R. Steinmann, H. Schunk, Robot Grippers (Wiley-VCH) – forward and inverse kinematics of planar arms, gripping and holding forces.", "J. J. Craig, Introduction to Robotics: Mechanics and Control (Pearson); G. J. Monkman, S. Hesse, R. Steinmann, H. Schunk, Robot Grippers (Wiley-VCH) – Vorwärts- und Rückwärtskinematik ebener Arme, Greif- und Haltekräfte."),
            ["S45"] = new("M. Mitschke, H. Wallentowitz, Dynamik der Kraftfahrzeuge (Springer Vieweg) – driving resistances, required power, steady-state cornering and turning circle.", "M. Mitschke, H. Wallentowitz, Dynamik der Kraftfahrzeuge (Springer Vieweg) – Fahrwiderstände, Leistungsbedarf, stationäre Kreisfahrt und Wendekreis."),
        };

        /// <summary>The citation of <paramref name="id"/> ("S7" or "[S7]"); null for unknown ids.</summary>
        public static I18nText? Get(string? id)
        {
            if (id is null || id.Trim().Length == 0) return null;
            var key = id.Trim().Trim('[', ']');
            return Entries.TryGetValue(key, out var t) ? t : null;
        }

        /// <summary>All ids in order (S1, S2 ...).</summary>
        public static IEnumerable<string> Ids => Entries.Keys;

        public static IReadOnlyList<RelationCitation> For(ValueTable table, IEnumerable<string> ids, Lang lang)
        {
            var indices = new SortedSet<int>();
            foreach (var id in ids)
                if (table.RelationsByObject.TryGetValue(id, out var relations)) indices.UnionWith(relations);
            return indices.Select(i =>
            {
                var bound = table.Relations[i];
                var relation = bound.Relation;
                return new RelationCitation(relation.Id, relation.Name.Get(lang), table.Formula(bound, lang),
                    relation.Source ?? "", Get(relation.Source)?.Get(lang) ?? "");
            }).Distinct().OrderBy(c => c.Name, System.StringComparer.Ordinal).ThenBy(c => c.Id, System.StringComparer.Ordinal).ToList();
        }
    }
}
