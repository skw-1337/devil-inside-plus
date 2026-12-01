// Tests automatiques du lanceur Devil Inside Plus, sans aucun fichier du jeu.
// - Reference (Doree) : pour chaque morceau, les octets d'origine, corriges et anciens, recopies ici a la main. Les
//   octets d'origine ont ete confrontes au vrai Devil.exe 1.01, les octets corriges a leur desassemblage. Toute
//   modification de la table de Jeu.cs doit etre reportee ici : les deux sont compares octet par octet.
// - Un Devil.exe synthetique est fabrique a partir de ces octets d'origine, puis les scenarios sont rejoues, y compris
//   la mise a jour des exe ecrits par les versions publiees (decrits ici en entier, pas tires de la table).
// - Les sauts (instruction et cible) et les adresses absolues sont verifies contre une liste independante.
// - Si la variable d'environnement DEVIL_EXE pointe sur un Devil.exe 1.01 d'origine (non corrige), les octets
//   d'origine sont aussi confrontes au fichier. La CI, qui n'a aucun fichier du jeu, saute cette partie.
// Code de sortie = nombre d'echecs. Lance par tester.bat et par la CI GitHub.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace DevilInsidePlus
{
    static class Tests
    {
        const int TailleExe = 3215360;                       // Devil.exe 1.01
        const string Sha101 = "284C62EF1898A36D92E62AE35D3014345B69FC4C345A95DE88817F6716242CE8";
        const int Base = 0x400000;                           // .text : offset fichier = VA - 0x400000
        const int ValeurFov = 0x8500;                        // K du correctif fov (4 octets, ecrit a part)
        const int Int3Debut = 0x84E0, Int3Fin = 0x85D0;      // remplissage int3 libre du 1.01 (fin exclue)
        static int echecs, total;

        // decalage fichier, octets d'origine, octets corriges, anciens acceptes (separes par |) ; "CC*n" = n octets int3
        static readonly string[,] Doree = {
            // horloge
            { "1BB2A5", "74 68", "EB 68", "" },
            // cd
            { "A2DB9", "75 36", "EB 36", "" },
            // musique : import WINMM.dll -> WinMX.dll
            { "2E5DEA", "57 49 4E 4D 4D 2E 64 6C 6C", "57 69 6E 4D 58 2E 64 6C 6C", "" },
            // fov : site, routine Hor+, cadrage des ralentis
            { "1B83D9", "DB 81 C4 00 00 00", "E8 12 01 E5 FF 90", "" },
            { "84F0", "CC*13", "DB 81 C4 00 00 00 D8 0D 00 85 40 00 C3", "" },
            { "17C3C3", "DB 83 BB 00 00 00", "D9 05 60 38 6A 00", "" },
            // surfaces : Lock, routine Lock, fin de l'affichage
            { "19186C", "FF 50 64 85 C0", "E8 9F 6C E7 FF", "" },
            { "8510", "CC*65", "53 BB 14 00 00 00 FF 74 24 18 FF 74 24 18 FF 74 24 18 FF 74 24 18 FF 74 24 18 8B 04 24 8B 00 FF 50 64 3D C2 01 76 88 75 12 4B 74 0F E8 EF CB 18 00 6A 32 FF 15 34 B1 BC 00 EB CB 5B 85 C0 C2 14 00", "" },
            { "195048", "A1 DC C6 BB 00 8B 0D D4 C6 BB 00 EB A8", "31 C0 EB 1B 90 90 90 90 90 90 90 90 90", "A1 DC C6 BB 00 8B 0D D4 C6 BB 00 EB 12" },
            // entrees : vidanges, clavier, souris, routines, touches relachees au repos
            { "111CD3", "50 68 24 CB 6C 00 E8 12 38 08", "EB 13 24 CB 6C 00 E8 12 38 08", "6A 32 FF 15 34 B1 BC 00 EB 04" },
            { "17E881", "50 68 24 CB 6C 00 E8 64 6C 01", "E9 2A FF FF FF 00 E8 64 6C 01", "6A 32 FF 15 34 B1 BC 00 EB 04" },
            { "193C40", "50 68 24 CB 6C", "E9 1B 49 E7 FF", "EB B1 24 CB 6C" },
            { "193D34", "50 68 7C 45 6D", "E9 47 48 E7 FF", "EB B8 7C 45 6D" },
            { "8560", "CC*21", "57 BF 9C DC BB 00 31 C0 B9 40 00 00 00 F3 AB 5F E9 60 B7 18 00", "" },
            { "8580", "CC*25", "31 C0 89 44 24 18 89 44 24 1C 89 44 24 20 89 44 24 24 31 D2 E9 B8 B7 18 00", "" },
            { "193BD0", "0F 84 EE 02 00 00", "0F 84 CA 49 E7 FF", "" },
            { "85A0", "CC*21", "57 BF 9C DC BB 00 31 C0 B9 40 00 00 00 F3 AB 5F E9 0F B9 18 00", "" },
        };

        static int Main()
        {
            string dossier = Path.Combine(Path.GetTempPath(), "DevilInsidePlusTests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Section("table des correctifs", Structure);
            Section("reference", Reference);
            Section("vrai Devil.exe", VraiExe);
            Section("sauts", Sauts);
            Section("facteur de champ", Facteur);
            Section("scenarios", () => Scenarios(Path.Combine(dossier, "jeu")));
            Section("configuration", () => Configurations(Path.Combine(dossier, "config")));
            Section("reglages", () => ReglagesAllerRetour(dossier));
            try { Directory.Delete(dossier, true); } catch { }
            Console.WriteLine();
            Console.WriteLine(echecs == 0 ? total + " tests, tout est bon" : echecs + " echec(s) sur " + total + " tests");
            return echecs;
        }

        static void Section(string nom, Action a)
        {
            try { a(); } catch (Exception e) { Verifier("exception inattendue dans " + nom + " : " + e, false); }
        }

        static void Verifier(string nom, bool ok) { total++; if (!ok) echecs++; Console.WriteLine((ok ? "OK     " : "ECHEC  ") + nom); }

        static string Sha(byte[] d) { using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(d)).Replace("-", ""); }

        static IEnumerable<Morceau> Morceaux() { return Jeu.Correctifs.SelectMany(c => c.Morceaux); }

        static byte[] Hex(string s)
        {
            var r = new List<byte>();
            foreach (var p in s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int etoile = p.IndexOf('*');
                if (etoile > 0) r.AddRange(Enumerable.Repeat(Convert.ToByte(p.Substring(0, etoile), 16), int.Parse(p.Substring(etoile + 1))));
                else r.Add(Convert.ToByte(p, 16));
            }
            return r.ToArray();
        }

        static int Lignes { get { return Doree.GetLength(0); } }
        static int Off(int i) { return Convert.ToInt32(Doree[i, 0], 16); }
        static byte[] Av(int i) { return Hex(Doree[i, 1]); }
        static byte[] Ap(int i) { return Hex(Doree[i, 2]); }
        static byte[][] An(int i) { return Doree[i, 3].Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).Select(Hex).ToArray(); }
        static void Ecrire(byte[] d, int o, string hex) { var b = Hex(hex); Array.Copy(b, 0, d, o, b.Length); }

        /// <summary>Devil.exe 1.01 synthetique : zeros, octets d'origine de la reference, int3 a la place de K.</summary>
        static byte[] Original()
        {
            var d = new byte[TailleExe];
            for (int i = 0; i < Lignes; i++) Ecrire(d, Off(i), Doree[i, 1]);
            Ecrire(d, ValeurFov, "CC*4");
            return d;
        }

        /// <summary>Exe tel que l'ont ecrit les versions publiees du lanceur (octets d'historique, pas ceux de la table).</summary>
        static byte[] Version(string v)
        {
            var d = Original();
            var nouveaux103 = new[] { "195048", "193BD0", "85A0", "17C3C3" };
            for (int i = 0; i < Lignes; i++)
            {
                string o = Doree[i, 0];
                bool absent = (v == "1.0.0/1.0.1" && (nouveaux103.Contains(o) || o == "8560" || o == "8580")) || (v == "1.0.2" && nouveaux103.Contains(o));
                Ecrire(d, Off(i), absent ? Doree[i, 1] : Doree[i, 2]);
            }
            if (v == "1.0.0/1.0.1")   // premier correctif entrees : Sleep(50) puis nouvel essai, sauts courts
            {
                Ecrire(d, 0x111CD3, "6A 32 FF 15 34 B1 BC 00 EB 04");
                Ecrire(d, 0x17E881, "6A 32 FF 15 34 B1 BC 00 EB 04");
                Ecrire(d, 0x193C40, "EB B1 24 CB 6C");
                Ecrire(d, 0x193D34, "EB B8 7C 45 6D");
            }
            if (v == "essai 1.0.3")   // premier build 1.0.3 (non publie) : fin de l'affichage en 2 octets
                Ecrire(d, 0x195048, "A1 DC C6 BB 00 8B 0D D4 C6 BB 00 EB 12");
            Array.Copy(BitConverter.GetBytes(0.75f), 0, d, ValeurFov, 4);   // K laisse par une partie precedente
            return d;
        }

        static Reglages Tous(bool actif)
        {
            return new Reglages { Resolution = "1920x1080", PatchHorloge = actif, PatchCD = actif, PatchMusique = actif, PatchFov = actif, PatchSurfaces = actif, PatchEntrees = actif };
        }

        static void Basculer(Reglages r, string id, bool v)
        {
            switch (id)
            {
                case "horloge": r.PatchHorloge = v; break;
                case "cd": r.PatchCD = v; break;
                case "musique": r.PatchMusique = v; break;
                case "fov": r.PatchFov = v; break;
                case "surfaces": r.PatchSurfaces = v; break;
                case "entrees": r.PatchEntrees = v; break;
                default: throw new ArgumentException("correctif sans case a cocher dans Reglages : " + id);
            }
        }

        static void Appliquer(Jeu j, Reglages r, string nom)
        {
            try { j.AppliquerCorrectifs(r); } catch (Exception e) { Verifier(nom + " : " + e.Message, false); }
        }

        static string Partout(string etat) { return string.Join(" ", Enumerable.Repeat(etat, Jeu.Correctifs.Length)); }

        /// <summary>K ecrit (fov coche) ou int3 (fov decoche) a 0x408500.</summary>
        static bool KConforme(byte[] exe, Reglages r)
        {
            var k = exe.Skip(ValeurFov).Take(4);
            return r.PatchFov ? k.SequenceEqual(BitConverter.GetBytes(Jeu.FacteurFov(r))) : k.All(b => b == 0xCC);
        }

        // ------------------------------------------------------------------ table des correctifs

        static void Structure()
        {
            Verifier("6 correctifs aux identifiants uniques", Jeu.Correctifs.Length == 6 && Jeu.Correctifs.Select(c => c.Id).Distinct().Count() == 6);
            foreach (var c in Jeu.Correctifs)
            {
                Verifier(c.Id + " : au moins un morceau", c.Morceaux.Length > 0);
                Verifier(c.Id + " : description de 100 caracteres au plus (deux lignes sur la tele)", !string.IsNullOrEmpty(c.Description) && c.Description.Length <= 100);
            }
            foreach (var m in Morceaux())
            {
                string n = string.Format("morceau 0x{0:X}", m.Offset);
                Verifier(n + " : avant, apres et anciens de meme longueur", m.Avant.Length == m.Apres.Length && m.Anciens.All(a => a.Length == m.Avant.Length));
                Verifier(n + " : apres differe de avant", !m.Avant.SequenceEqual(m.Apres));
                Verifier(n + " : dans le fichier", m.Offset >= 0x1000 && m.Offset + m.Avant.Length <= TailleExe);
                if (m.Avant.All(b => b == 0xCC))
                    Verifier(n + " : routine dans le remplissage int3 0x4084E0-0x4085CF", m.Offset >= Int3Debut && m.Offset + m.Avant.Length <= Int3Fin);
            }
            var plages = Morceaux().Select(m => new[] { m.Offset, m.Offset + m.Avant.Length })
                                   .Concat(new[] { new[] { ValeurFov, ValeurFov + 4 } }).OrderBy(p => p[0]).ToList();
            bool chevauche = false;
            for (int i = 1; i < plages.Count; i++) if (plages[i][0] < plages[i - 1][1]) chevauche = true;
            Verifier("aucun chevauchement entre morceaux (K du fov compris)", !chevauche);
        }

        static void Reference()
        {
            var morceaux = Morceaux().ToList();
            Verifier("la table compte autant de morceaux que la reference", morceaux.Count == Lignes);
            for (int i = 0; i < Lignes; i++)
            {
                int o = Off(i); var m = morceaux.FirstOrDefault(x => x.Offset == o);
                string n = string.Format("morceau 0x{0:X}", o);
                if (m == null) { Verifier(n + " : present dans la table", false); continue; }
                Verifier(n + " : octets d'origine = reference", m.Avant.SequenceEqual(Av(i)));
                Verifier(n + " : octets corriges = reference", m.Apres.SequenceEqual(Ap(i)));
                var an = An(i);
                Verifier(n + " : anciens = reference", m.Anciens.Length == an.Length && m.Anciens.Zip(an, (x, y) => x.SequenceEqual(y)).All(v => v));
            }
            var musique = Jeu.Correctifs.First(c => c.Id == "musique").Morceaux[0];
            Verifier("musique : l'import devient WinMX.dll, le fichier que le lanceur cherche", Encoding.ASCII.GetString(musique.Apres) == "WinMX.dll");
            var fov = Jeu.Correctifs.First(c => c.Id == "fov").Morceaux;
            Verifier("fov : la routine commence par l'instruction deplacee du site", fov[1].Apres.Take(fov[0].Avant.Length).SequenceEqual(fov[0].Avant));
        }

        static void VraiExe()
        {
            string f = Environment.GetEnvironmentVariable("DEVIL_EXE");
            if (string.IsNullOrEmpty(f)) { Console.WriteLine("--     vrai Devil.exe : ignore (variable DEVIL_EXE absente)"); return; }
            var d = File.ReadAllBytes(f);
            Verifier("vrai Devil.exe : version 1.01 d'origine (SHA-256)", Sha(d) == Sha101);
            for (int i = 0; i < Lignes; i++)
            {
                var b = Av(i);
                Verifier(string.Format("vrai Devil.exe : octets d'origine a 0x{0:X}", Off(i)), d.Skip(Off(i)).Take(b.Length).SequenceEqual(b));
            }
            Verifier("vrai Devil.exe : int3 a la place de K", d.Skip(ValeurFov).Take(4).All(x => x == 0xCC));
        }

        /// <summary>Cible d'un saut ou d'un appel relatif : E8/E9 rel32, EB/7x rel8, 0F 8x rel32 ; -1 sinon.</summary>
        static long Cible(byte[] d, int va)
        {
            int o = va - Base; byte b = d[o];
            if (b == 0xE8 || b == 0xE9) return va + 5L + BitConverter.ToInt32(d, o + 1);
            if (b == 0xEB || (b >= 0x70 && b <= 0x7F)) return va + 2L + (sbyte)d[o + 1];
            if (b == 0x0F && d[o + 1] >= 0x80 && d[o + 1] <= 0x8F) return va + 6L + BitConverter.ToInt32(d, o + 2);
            return -1;
        }

        static void Sauts()
        {
            var d = Original();
            foreach (var m in Morceaux()) Array.Copy(m.Apres, 0, d, m.Offset, m.Apres.Length);
            // (VA de l'instruction, code d'operation attendu, cible attendue) ; 0x0F84 = je rel32
            var sauts = new[,] {
                { 0x5BB2A5, 0xEB, 0x5BB30F },     // horloge : jmp vers le chemin QueryPerformanceCounter
                { 0x4A2DB9, 0xEB, 0x4A2DF1 },     // cd : jmp par-dessus la boucle "inserez le CD"
                { 0x5B83D9, 0xE8, 0x4084F0 },     // fov : call de la routine Hor+
                { 0x59186C, 0xE8, 0x408510 },     // surfaces : call de la routine Lock
                { 0x408537, 0x75, 0x40854B },     // routine Lock : jne fin
                { 0x40853A, 0x74, 0x40854B },     // routine Lock : jz fin
                { 0x40853C, 0xE8, 0x595130 },     // routine Lock : call RestoreAllSurfaces
                { 0x408549, 0xEB, 0x408516 },     // routine Lock : jmp reessai
                { 0x59504A, 0xEB, 0x595067 },     // surfaces : jmp fin de l'affichage apres une restauration
                { 0x511CD3, 0xEB, 0x511CE8 },     // entrees : sortie de la vidange du clavier (menu)
                { 0x57E881, 0xE9, 0x57E7B0 },     // entrees : sortie de la vidange du clavier (video)
                { 0x593C40, 0xE9, 0x408560 },     // entrees : clavier sans focus
                { 0x408570, 0xE9, 0x593CD5 },     // routine clavier : vers la lecture de la souris
                { 0x593D34, 0xE9, 0x408580 },     // entrees : souris sans focus
                { 0x408594, 0xE9, 0x593D51 },     // routine souris : applique l'etat vide
                { 0x593BD0, 0x0F84, 0x4085A0 },   // entrees : jeu inactif -> touches relachees
                { 0x4085B0, 0xE9, 0x593EC4 },     // routine touches : vers la boucle de messages
            };
            for (int i = 0; i < sauts.GetLength(0); i++)
            {
                int va = sauts[i, 0], op = sauts[i, 1], o = va - Base;
                bool bonOp = op > 0xFF ? d[o] == (op >> 8) && d[o + 1] == (op & 0xFF) : d[o] == op;
                Verifier(string.Format("0x{0:X} : instruction {1:X} vers 0x{2:X}", va, op, sauts[i, 2]), bonOp && Cible(d, va) == sauts[i, 2]);
            }
            // (VA de l'operande, valeur attendue)
            var absolus = new[,] {
                { 0x4084F8, 0x408500 },   // routine Hor+ : fmul dword [K]
                { 0x408545, 0xBCB134 },   // routine Lock : call [Sleep]
                { 0x408562, 0xBBDC9C },   // routine clavier : etat des 256 touches
                { 0x4085A2, 0xBBDC9C },   // routine touches : etat des 256 touches
                { 0x57C3C5, 0x6A3860 },   // cadrage des ralentis : fld dword [640.0]
            };
            for (int i = 0; i < absolus.GetLength(0); i++)
                Verifier(string.Format("operande a 0x{0:X} = 0x{1:X}", absolus[i, 0], absolus[i, 1]), BitConverter.ToInt32(d, absolus[i, 0] - Base) == absolus[i, 1]);
        }

        static void Facteur()
        {
            var r = new Reglages { Resolution = "1920x1080", FovBonus = 0 };
            Verifier("K = 0,75 en 1920x1080 (Hor+)", Math.Abs(Jeu.FacteurFov(r) - 0.75f) < 1e-5);
            r.FovBonus = 40;
            Verifier("K = 0,75 x 100/140 en 1920x1080 avec +40 %", Math.Abs(Jeu.FacteurFov(r) - 0.75f * 100f / 140f) < 1e-5);
            r.Resolution = "1024x768"; r.FovBonus = 0;
            Verifier("K = 1 en 4:3", Math.Abs(Jeu.FacteurFov(r) - 1f) < 1e-5);
        }

        // ------------------------------------------------------------------ application sur un dossier de jeu

        static byte Inattendu(Morceau m, int k)
        {
            for (int x = 0x5A; ; x = (x + 1) & 0xFF)
            {
                byte b = (byte)(m.Avant[k] ^ x);
                if (b != m.Avant[k] && b != m.Apres[k] && m.Anciens.All(a => a[k] != b)) return b;
            }
        }

        static void Scenarios(string dossier)
        {
            Directory.CreateDirectory(dossier);
            var j = new Jeu(dossier);
            string winmx = Path.Combine(dossier, "WinMX.dll");
            File.WriteAllBytes(winmx, new byte[] { 0 });
            var orig = Original(); string sOrig = Sha(orig);
            string sauvegarde = Path.Combine(j.Originaux, "Devil.exe");
            var tout = Tous(true); var rien = Tous(false);
            Func<string> etats = () => string.Join(" ", Jeu.Correctifs.Select(c => j.Etat(c)));
            Func<byte[]> exe = () => File.ReadAllBytes(j.Exe);

            // 1. exe 1.01 d'origine : application complete puis retour exact a l'original
            File.WriteAllBytes(j.Exe, orig);
            Verifier("1.01 : tous les correctifs absents", etats() == Partout("absent"));
            Appliquer(j, tout, "1.01 : application");
            Verifier("1.01 : tous les correctifs appliques", etats() == Partout("applique"));
            Verifier("1.01 : copie d'origine identique a l'original", File.Exists(sauvegarde) && Sha(File.ReadAllBytes(sauvegarde)) == sOrig);
            Verifier("1.01 : K ecrit a 0x408500", KConforme(exe(), tout));
            Appliquer(j, rien, "tout decoche");
            Verifier("tout decoche : exe identique a l'original", Sha(exe()) == sOrig);

            // 1b. un seul morceau d'un correctif revenu a l'origine : le correctif n'est plus "applique" mais "ancien"
            var complet = (byte[])orig.Clone();
            foreach (var m in Morceaux()) Array.Copy(m.Apres, 0, complet, m.Offset, m.Apres.Length);
            foreach (var c in Jeu.Correctifs.Where(x => x.Morceaux.Length > 1))
                foreach (var m in c.Morceaux)
                {
                    var d = (byte[])complet.Clone(); Array.Copy(m.Avant, 0, d, m.Offset, m.Avant.Length);
                    File.WriteAllBytes(j.Exe, d);
                    Verifier(string.Format("{0} sans son morceau 0x{1:X} : ancien", c.Id, m.Offset), j.Etat(c) == "ancien");
                }

            // 2. un correctif decoche a la fois (K suit la case fov)
            foreach (var c in Jeu.Correctifs)
            {
                var r = Tous(true); Basculer(r, c.Id, false);
                File.WriteAllBytes(j.Exe, orig);
                Appliquer(j, r, "sans " + c.Id);
                Verifier("sans " + c.Id + " : lui seul absent", Jeu.Correctifs.All(x => j.Etat(x) == (x == c ? "absent" : "applique")));
                Verifier("sans " + c.Id + " : K conforme a la case fov", KConforme(exe(), r));
            }

            // 3. sans WinMX.dll, la musique reste retiree : sinon le jeu importerait une DLL absente et ne demarrerait pas
            File.Delete(winmx);
            File.WriteAllBytes(j.Exe, orig);
            Appliquer(j, tout, "sans WinMX.dll");
            Verifier("sans WinMX.dll : musique absente, le reste applique", Jeu.Correctifs.All(x => j.Etat(x) == (x.Id == "musique" ? "absent" : "applique")));
            File.WriteAllBytes(winmx, new byte[] { 0 });

            // 4. exe ecrits par les versions publiees : reconnus, mis a jour, copie d'origine et restauration exactes
            var attendus = new Dictionary<string, string> {
                { "1.0.0/1.0.1", "applique applique applique ancien ancien ancien" },
                { "1.0.2", "applique applique applique ancien ancien ancien" },
                { "essai 1.0.3", "applique applique applique applique ancien applique" },
            };
            foreach (var v in attendus.Keys)
            {
                if (File.Exists(sauvegarde)) File.Delete(sauvegarde);
                File.WriteAllBytes(j.Exe, Version(v));
                Verifier(v + " : etats " + attendus[v], etats() == attendus[v]);
                Appliquer(j, tout, v + " : mise a jour");
                Verifier(v + " : tous les correctifs appliques", etats() == Partout("applique"));
                Verifier(v + " : copie d'origine refaite identique a l'original", File.Exists(sauvegarde) && Sha(File.ReadAllBytes(sauvegarde)) == sOrig);
                j.RestaurerExe();
                Verifier(v + " : restauration identique a l'original", Sha(exe()) == sOrig);
                // cas reel : la copie d'origine existe deja et ne doit pas bouger
                File.WriteAllBytes(j.Exe, Version(v));
                string sCopie = Sha(File.ReadAllBytes(sauvegarde));
                Appliquer(j, tout, v + " : mise a jour avec copie existante");
                Verifier(v + " : copie d'origine existante gardee, tout applique", Sha(File.ReadAllBytes(sauvegarde)) == sCopie && etats() == Partout("applique"));
            }

            // 5. exe inconnu : un octet inattendu au debut ou a la fin d'un morceau -> refus, exe intact, etat "inconnu"
            foreach (var c in Jeu.Correctifs)
                foreach (var m in c.Morceaux)
                    foreach (int k in new[] { 0, m.Avant.Length - 1 }.Distinct())
                    {
                        var d = (byte[])orig.Clone(); d[m.Offset + k] = Inattendu(m, k);
                        File.WriteAllBytes(j.Exe, d); string sD = Sha(d);
                        bool refuse = false; try { j.AppliquerCorrectifs(tout); } catch (ExeInconnu) { refuse = true; }
                        Verifier(string.Format("octet inconnu a 0x{0:X} : refus, exe intact, {1} inconnu", m.Offset + k, c.Id),
                            refuse && Sha(exe()) == sD && j.Etat(c) == "inconnu");
                    }
            var inconnu = (byte[])orig.Clone(); inconnu[0x1BB2A5] = 0x90;
            File.WriteAllBytes(j.Exe, inconnu);
            bool erreur = false; try { j.AppliquerCorrectifs(rien); } catch (Exception) { erreur = true; }
            Verifier("exe inconnu, tout decoche : pas d'erreur, exe intact", !erreur && Sha(exe()) == Sha(inconnu));
        }

        // ------------------------------------------------------------------ fichiers de configuration et reglages

        static Dictionary<string, Dictionary<string, string>> Sections(string texte)
        {
            var r = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> s = null;
            foreach (var l in texte.Split(new[] { "\r\n" }, StringSplitOptions.None))
            {
                var t = l.Trim();
                if (t.StartsWith("[") && t.EndsWith("]")) { s = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); r[t.Substring(1, t.Length - 2)] = s; continue; }
                int eg = t.IndexOf('=');
                if (s != null && eg > 0 && !t.StartsWith(";") && !t.StartsWith("//")) s[t.Substring(0, eg).Trim()] = t.Substring(eg + 1).Trim();
            }
            return r;
        }

        static void Controler(string fichier, string texte, string[,] attendu)
        {
            var s = Sections(texte);
            for (int i = 0; i < attendu.GetLength(0); i++)
            {
                Dictionary<string, string> sec; string v = null;
                if (s.TryGetValue(attendu[i, 0], out sec)) sec.TryGetValue(attendu[i, 1], out v);
                Verifier(string.Format("{0} : [{1}] {2} = {3}", fichier, attendu[i, 0], attendu[i, 1], attendu[i, 2]), v == attendu[i, 2]);
            }
            Verifier(fichier + " : fins de ligne Windows", !texte.Replace("\r\n", "").Contains("\n"));
        }

        static void Configurations(string dossier)
        {
            Directory.CreateDirectory(dossier);
            var j = new Jeu(dossier);
            var latin1 = Encoding.GetEncoding(1252);
            string ini = Path.Combine(dossier, "Config.ini");
            File.WriteAllText(ini, "[GAME]\r\nSlowMotion = TRUE\r\nMirrors = TRUE\r\n\r\n[CONTROLS]\r\nCameraEx = 16777262\r\nForwardMove = 16777233\r\n", latin1);
            j.EcrireConfigIni(new Reglages { Resolution = "1600x900", Eclairage = "LOW", Ombres = "MEDIUM", Textures = "HIGH",
                Ralenti = false, Miroirs = false, CamerasFlottantes = true, Soustitres = false,
                VolumeGeneral = 11, VolumeEffets = 22, VolumeMusique = 33, VolumeVoix = 44, Eax = false });
            string t = File.ReadAllText(ini, latin1);
            Controler("Config.ini", t, new[,] {
                { "VIDEO", "Resolution", "1600x900" }, { "VIDEO", "Device", "display" },
                { "DETAILS", "Lighting", "LOW" }, { "DETAILS", "ShadowMap", "MEDIUM" }, { "DETAILS", "TextureDetails", "HIGH" },
                { "GAME", "SlowMotion", "FALSE" }, { "GAME", "Mirrors", "FALSE" }, { "GAME", "FloatingCameras", "TRUE" }, { "GAME", "GameTextes", "FALSE" },
                { "SOUND", "GeneralVolume", "11" }, { "SOUND", "SFXVolume", "22" }, { "SOUND", "CDVolume", "33" }, { "SOUND", "VoiceVolume", "44" }, { "SOUND", "EAX", "FALSE" },
                { "LANGUAGE", "Language", "Fr" },
                { "CONTROLS", "CameraEx", "16777262" }, { "CONTROLS", "ForwardMove", "16777233" },
            });
            Verifier("Config.ini : touches du joueur intactes, dans l'ordre", t.Contains("\r\nCameraEx = 16777262\r\nForwardMove = 16777233\r\n"));

            string conf = Path.Combine(dossier, "dgVoodoo.conf");
            File.WriteAllText(conf, "[General]\r\nFullScreenMode = true\r\n\r\n[GeneralExt]\r\nFPSLimit = 0\r\n\r\n[DirectX]\r\nAntialiasing = off\r\n");
            j.EcrireDgVoodooConf(new Reglages { Resolution = "1600x900", PleinEcran = false, FpsMax = 120, Antialiasing = "4x", Anisotrope = 8,
                MipmapsAuto = false, VSync = false, Surechantillonnage = 2 });
            Controler("dgVoodoo.conf", File.ReadAllText(conf), new[,] {
                { "General", "OutputAPI", "d3d11_fl11_0" }, { "General", "FullScreenMode", "false" }, { "General", "ScalingMode", "stretched_ar" },
                { "GeneralExt", "WindowedAttributes", "borderless, fullscreensize" }, { "GeneralExt", "FPSLimit", "120" },
                { "DirectX", "Resolution", "2x" }, { "DirectX", "Antialiasing", "4x" }, { "DirectX", "Filtering", "8" },
                { "DirectX", "Mipmapping", "appdriven" }, { "DirectX", "ForceVerticalSync", "false" },
                { "DirectX", "DisableAltEnterToToggleScreenMode", "true" },
                { "DirectXExt", "ExtraEnumeratedResolutions", "1600x900" },
            });
        }

        static void ReglagesAllerRetour(string dossier)
        {
            Directory.CreateDirectory(dossier);
            string f = Path.Combine(dossier, "reglages-test.ini");
            var r = new Reglages(); int n = 1;
            foreach (var c in typeof(Reglages).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (c.FieldType == typeof(bool)) c.SetValue(r, !(bool)c.GetValue(r));
                else if (c.FieldType == typeof(int)) c.SetValue(r, 1000 + n++);
                else if (c.FieldType == typeof(string)) c.SetValue(r, "valeur" + n++);
            }
            r.Enregistrer(f);
            var s = Reglages.Charger(f);
            Func<Reglages, string> texte = x => string.Join("|", x.EnPaires().Select(kv => kv.Key + "=" + kv.Value));
            Verifier("reglages : chaque champ change survit a enregistrer puis charger", texte(s) == texte(r));
        }
    }
}
