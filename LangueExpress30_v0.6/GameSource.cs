using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LangueExpress {
    public class AppConfig {
        public string app_name { get; set; }
        public string version { get; set; }
        public int session_minutes { get; set; }
        public bool fullscreen { get; set; }
        public bool sound_enabled { get; set; }
        public bool use_windows_dictionary { get; set; }
        public int src_lang { get; set; }
        public int tgt_lang { get; set; }
        public int difficulty_idx { get; set; }
        public int total_xp { get; set; }
        public int best_score { get; set; }
        public int highest_level { get; set; }
        public string[] languages { get; set; }
    }

    public class WordItem {
        public string Category;
        public int Tier;
        public string Fr;
        public string En;
        public string Es;
        public string JpRomaji;
        public string JpKana;
        public string IconType;

        public WordItem(string c, int tier, string fr, string en, string es, string jpR, string jpK, string icon) {
            Category = c; Tier = tier; Fr = fr; En = en; Es = es; JpRomaji = jpR; JpKana = jpK; IconType = icon;
        }
    }

    public class LessonRow {
        public string Title;
        public string RuleBannerTitle;
        public string RuleBannerDesc;
        public string[] CardTop;
        public string[] CardMain;
        public string[] CardBottom;
        public Color ThemeColor;

        public LessonRow(string title, string bTitle, string bDesc, string[] top, string[] main, string[] bot, Color col) {
            Title = title; RuleBannerTitle = bTitle; RuleBannerDesc = bDesc;
            CardTop = top; CardMain = main; CardBottom = bot; ThemeColor = col;
        }
    }

    public class Particle {
        public float X, Y, VX, VY, Size, Life, MaxLife;
        public Color Col;
        public bool IsSparkle;
    }

    public class FloatingText {
        public string Text;
        public float X, Y, VY, Life;
        public Color Col;
    }

    public class BubbleTarget {
        public int Index;
        public string Label;
        public float X, Y, BaseY, Radius, Phase, Scale;
        public Color BaseColor;
        public int State; // 0 = normal, 1 = correct, 2 = wrong
    }

    public class WindowsDictionaryBridge {
        [DllImport("imm32.dll", CharSet = CharSet.Unicode)]
        private static extern bool ImmIsIME(IntPtr hkl);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadKeyboardLayout(string pwszKLID, uint Flags);

        private const uint KLF_ACTIVATE = 0x00000001;
        private const uint KLF_NOTELLSHELL = 0x00000080;

        public bool IsSystemReady { get; private set; }
        public string EngineSummary { get; private set; }
        private Dictionary<int, string> cultureTags = new Dictionary<int, string>();
        private Dictionary<int, List<string>> systemLexicon = new Dictionary<int, List<string>>();

        public WindowsDictionaryBridge() {
            cultureTags[0] = "fr-FR";
            cultureTags[1] = "en-US";
            cultureTags[2] = "es-ES";
            cultureTags[3] = "ja-JP";

            int i;
            for (i = 0; i < 4; i++) systemLexicon[i] = new List<string>();
            LoadWindowsDictionaries();
        }

        public void LoadWindowsDictionaries() {
            int loadedCount = 0;
            int i;
            for (i = 0; i < 4; i++) {
                systemLexicon[i].Clear();
                string tag = cultureTags[i];
                try {
                    CultureInfo ci = new CultureInfo(tag);
                    string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    string[] candidateDirs = new string[] {
                        Path.Combine(winDir, "Globalization"),
                        Path.Combine(winDir, "InputMethod", "JPN"),
                        Path.Combine(winDir, "IME"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "IME")
                    };

                    int d;
                    for (d = 0; d < candidateDirs.Length; d++) {
                        if (Directory.Exists(candidateDirs[d])) {
                            try {
                                string[] files = Directory.GetFiles(candidateDirs[d], "*.lex", SearchOption.AllDirectories);
                                int f;
                                for (f = 0; f < files.Length && f < 8; f++) {
                                    string fn = Path.GetFileName(files[f]);
                                    if (!systemLexicon[i].Contains(fn)) {
                                        systemLexicon[i].Add(fn);
                                        loadedCount++;
                                    }
                                }
                            } catch { }
                        }
                    }

                    string cultEntry = "WinCulture:" + ci.Name + " (" + ci.DisplayName + ")";
                    if (!systemLexicon[i].Contains(cultEntry)) systemLexicon[i].Add(cultEntry);
                } catch { }
            }

            IsSystemReady = true;
            EngineSummary = "Dictionnaire Windows actif (Win7-Win11) • " + loadedCount + " index systeme";
        }

        public bool ActivateLanguageLayout(int langIdx) {
            try {
                string klid = "0000040C";
                if (langIdx == 1) klid = "00000409";
                else if (langIdx == 2) klid = "00000C0A";
                else if (langIdx == 3) klid = "00000411";
                IntPtr hkl = LoadKeyboardLayout(klid, KLF_ACTIVATE | KLF_NOTELLSHELL);
                if (hkl != IntPtr.Zero) {
                    bool isIme = ImmIsIME(hkl);
                    if (isIme) EngineSummary = "Dictionnaire Windows + IME Japonais pret";
                    return true;
                }
            } catch { }
            return false;
        }

        public string GetDictionaryInfo(int langIdx) {
            try {
                string tag = cultureTags.ContainsKey(langIdx) ? cultureTags[langIdx] : "fr-FR";
                CultureInfo ci = new CultureInfo(tag);
                int lexCount = systemLexicon.ContainsKey(langIdx) ? systemLexicon[langIdx].Count : 0;
                return ci.EnglishName + " [" + ci.Name + "] • Entrees Win: " + lexCount;
            } catch {
                return "Windows Dict";
            }
        }
    }

    public class MainForm : Form {
        private string appVersion = "0.6";
        private int sessionMinutes = 30;
        private int secondsLeft = 1800;
        private bool startFullscreen = true;
        private bool soundEnabled = true;
        private bool useWindowsDictionary = true;

        private WindowsDictionaryBridge winDict = new WindowsDictionaryBridge();

        private Timer animTimer;
        private Timer clockTimer;

        private List<WordItem> allVocab = new List<WordItem>();
        private List<WordItem> activeVocab = new List<WordItem>();
        private Dictionary<int, List<LessonRow>> langLessons = new Dictionary<int, List<LessonRow>>();

        private List<Particle> particles = new List<Particle>();
        private List<FloatingText> floatTexts = new List<FloatingText>();
        private List<BubbleTarget> bubbles = new List<BubbleTarget>();

        private int screenState = 0;
        private int srcLangIdx = 0;
        private int tgtLangIdx = 3;
        private int tierFilter = 0;

        private int difficultyIdx = 0;
        private string[] diffNames = new string[] { "Normal", "Hardcore", "Impossible" };
        // Palette pastel chill & mignonne tout en restant tres lisible
        private Color[] diffColors = new Color[] {
            Color.FromArgb(125, 169, 252), // Bleu ciel pastel
            Color.FromArgb(251, 176, 108), // Abricot doux
            Color.FromArgb(244, 114, 152)  // Rose framboise mignon
        };

        private const int QUESTIONS_PER_LEVEL = 5;
        private int totalXP = 0;
        private int bestScore = 0;
        private int score = 0;
        private int combo = 0;
        private int currentLevel = 1;
        private int highestLevel = 1;
        private int questionsInLevel = 0;
        private float levelQuestionTimer = 0f;

        private string[] langNames = new string[] { "Francais", "Anglais", "Espagnol", "Japonais" };
        private string[] langCodes = new string[] { "FR", "EN", "ES", "JP" };
        private string[] langSubs = new string[] {
            "Dict. FR • Douceur & bases",
            "Dict. EN • Sons & mots chill",
            "Dict. ES • Soleil & genre",
            "Dict. JP • Kana & A-I-U-E-O"
        };
        private Color[] langColors = new Color[] {
            Color.FromArgb(116, 165, 252), // Pastel bleu
            Color.FromArgb(251, 133, 148), // Pastel corail/rose
            Color.FromArgb(252, 196, 112), // Pastel miel/peche
            Color.FromArgb(232, 138, 204)  // Pastel lavande-rose
        };

        private int currentWordIdx = 0;
        private WordItem currentWord;
        private bool roundSolved = false;
        private float roundTransitionTimer = 0f;

        private int lessonRowIdx = 0;
        private int lessonColTarget = 0;
        private bool lessonQuizActive = false;

        private float mapYaw = -0.32f;
        private float mapPitch = 0.52f;
        private bool mapDragging = false;
        private Point lastDragPt = Point.Empty;

        private float cardAnimScale = 1.0f;
        private float shakeTime = 0f;
        private float globalTime = 0f;
        private Point mousePos = Point.Empty;

        private Rectangle[] rectCfgTarget = new Rectangle[4];
        private Rectangle[] rectCfgSource = new Rectangle[4];
        private Rectangle[] rectCfgDiff = new Rectangle[3];
        private Rectangle rectCfgDurationMinus, rectCfgDurationPlus;
        private Rectangle rectCfgSound, rectCfgFullscreen, rectCfgWinDict, rectCfgResetXP, rectCfgStart, rectCfgQuit;

        private Rectangle rectBtnMode1, rectBtnMode2, rectBtnMode3, rectBtnMode4, rectBtnCfgOpen, rectBtnExit;
        private Rectangle rectBtnSrc, rectBtnTgt, rectBtnLvl, rectBtnNext, rectBtnLessonToggle;
        private Rectangle rectMapPrevPage, rectMapNextPage;
        private Rectangle[] rectLessonRows = new Rectangle[7];
        private Rectangle[] rectMapNodes = new Rectangle[10];
        private int mapPage = 0;

        private Random rng = new Random();

        public MainForm() {
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            LoadConfig();
            SyncLevelFromXP();
            InitData();

            this.Text = "Langue Express 30 • Edition Chill & Mignon (Win7-Win11 v" + appVersion + ")";
            if (startFullscreen) {
                this.FormBorderStyle = FormBorderStyle.None;
                this.WindowState = FormWindowState.Maximized;
            } else {
                this.Size = new Size(1280, 768);
                this.StartPosition = FormStartPosition.CenterScreen;
            }

            this.KeyPreview = true;
            this.KeyDown += OnKeyDownHandler;
            this.MouseMove += OnMouseMoveHandler;
            this.MouseDown += OnMouseDownHandler;
            this.MouseUp += (s, e) => { mapDragging = false; };
            this.Resize += (s, e) => { LayoutUI(); if (screenState == 1) LayoutBubbles(); };

            FilterVocab();
            LayoutUI();

            animTimer = new Timer();
            animTimer.Interval = 16;
            animTimer.Tick += OnAnimTick;
            animTimer.Start();

            clockTimer = new Timer();
            clockTimer.Interval = 1000;
            clockTimer.Tick += (s, e) => {
                if (screenState != 0) {
                    if (secondsLeft > 0) secondsLeft--;
                    else {
                        clockTimer.Stop();
                        SpawnConfetti(this.ClientSize.Width / 2f, this.ClientSize.Height / 2f, 120);
                    }
                }
            };
            clockTimer.Start();
        }

        private void SyncLevelFromXP() {
            currentLevel = (totalXP / 100) + 1;
            questionsInLevel = (totalXP % 100) / 20;
            if (questionsInLevel >= QUESTIONS_PER_LEVEL) questionsInLevel = QUESTIONS_PER_LEVEL - 1;
            if (currentLevel > highestLevel) highestLevel = currentLevel;
            mapPage = ((currentLevel - 1) % 100) / 10;
        }

        private int GetChapterNumber(int lvl) {
            return ((lvl - 1) / 100) + 1;
        }

        private int GetLevelInChapter(int lvl) {
            return ((lvl - 1) % 100) + 1;
        }

        private float GetQuestionTimeLimit() {
            if (difficultyIdx == 1) return 10.0f;
            if (difficultyIdx == 2) return 5.0f;
            return 0f;
        }

        private void ResetQuestionTimer() {
            levelQuestionTimer = GetQuestionTimeLimit();
        }

        private void RecordCorrectAnswer(float fx, float fy, int basePts) {
            combo++;
            float mult = (difficultyIdx == 2) ? 2.0f : ((difficultyIdx == 1) ? 1.5f : 1.0f);
            int gained = (int)Math.Round((basePts + (combo - 1) * 5) * mult);
            score += gained;
            if (score > bestScore) bestScore = score;

            int oldChap = GetChapterNumber(currentLevel);
            totalXP += 20;
            questionsInLevel++;

            string extraMsg = "";
            if (questionsInLevel >= QUESTIONS_PER_LEVEL) {
                questionsInLevel = 0;
                currentLevel++;
                if (currentLevel > highestLevel) highestLevel = currentLevel;
                mapPage = ((currentLevel - 1) % 100) / 10;
                int newChap = GetChapterNumber(currentLevel);
                if (newChap > oldChap) {
                    extraMsg = "  |  CHAPITRE " + newChap + " DEBLOQUE !";
                    SpawnConfetti(this.ClientSize.Width / 2f, this.ClientSize.Height / 2f, 130);
                } else {
                    extraMsg = "  |  NIVEAU " + currentLevel + " !";
                    SpawnBurst(fx, fy, Color.FromArgb(253, 224, 71), 45, true);
                }
            }

            AddFloatingText("+" + gained + " PTS  (" + questionsInLevel + "/5)" + extraMsg, fx, fy - 42f, Color.FromArgb(134, 239, 172));
            SaveConfig();
        }

        private void RecordWrongAnswer(float fx, float fy, string reason) {
            combo = 0;
            shakeTime = 0.35f;
            PlaySfx(false);

            if (difficultyIdx == 1) {
                score = Math.Max(0, score - 15);
                if (questionsInLevel > 0) {
                    questionsInLevel--;
                    totalXP = Math.Max(0, totalXP - 20);
                }
                AddFloatingText("HARDCORE : -15 PTS ! (" + reason + ")", fx, fy - 25f, Color.FromArgb(253, 186, 116));
            } else if (difficultyIdx == 2) {
                score = 0;
                int baseLevelXP = (currentLevel - 1) * 100;
                totalXP = baseLevelXP;
                questionsInLevel = 0;
                AddFloatingText("IMPOSSIBLE : NIVEAU REINITIALISE !", fx, fy - 25f, Color.FromArgb(251, 113, 133));
            } else {
                AddFloatingText(reason, fx, fy - 20f, Color.FromArgb(253, 164, 175));
            }
            SaveConfig();
        }

        private void LoadConfig() {
            try {
                if (File.Exists("config.json")) {
                    string json = File.ReadAllText("config.json");
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    AppConfig cfg = ser.Deserialize<AppConfig>(json);
                    if (cfg != null) {
                        if (!string.IsNullOrEmpty(cfg.version)) appVersion = cfg.version;
                        if (cfg.session_minutes > 0) { sessionMinutes = cfg.session_minutes; secondsLeft = sessionMinutes * 60; }
                        startFullscreen = cfg.fullscreen;
                        soundEnabled = cfg.sound_enabled;
                        useWindowsDictionary = cfg.use_windows_dictionary;
                        if (cfg.src_lang >= 0 && cfg.src_lang < 4) srcLangIdx = cfg.src_lang;
                        if (cfg.tgt_lang >= 0 && cfg.tgt_lang < 4 && cfg.tgt_lang != srcLangIdx) tgtLangIdx = cfg.tgt_lang;
                        if (cfg.difficulty_idx >= 0 && cfg.difficulty_idx < 3) difficultyIdx = cfg.difficulty_idx;
                        if (cfg.total_xp >= 0) totalXP = cfg.total_xp;
                        if (cfg.best_score >= 0) bestScore = cfg.best_score;
                        if (cfg.highest_level >= 1) highestLevel = cfg.highest_level;
                    }
                }
            } catch { }
        }

        private void SaveConfig() {
            try {
                AppConfig cfg = new AppConfig();
                cfg.app_name = "Langue Express 30";
                cfg.version = appVersion;
                cfg.session_minutes = sessionMinutes;
                cfg.fullscreen = startFullscreen;
                cfg.sound_enabled = soundEnabled;
                cfg.use_windows_dictionary = useWindowsDictionary;
                cfg.src_lang = srcLangIdx;
                cfg.tgt_lang = tgtLangIdx;
                cfg.difficulty_idx = difficultyIdx;
                cfg.total_xp = totalXP;
                cfg.best_score = bestScore;
                cfg.highest_level = highestLevel;
                cfg.languages = langNames;
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText("config.json", ser.Serialize(cfg));
            } catch { }
        }

        private void PlaySfx(bool good) {
            if (!soundEnabled) return;
            try {
                if (good) SystemSounds.Asterisk.Play();
                else SystemSounds.Hand.Play();
            } catch { }
        }

        private void InitData() {
            allVocab.Add(new WordItem("Salutations", 1, "Bonjour", "Hello", "Hola", "Konnichiwa", "\u3053\u3093\u306B\u3061\u306F", "sun"));
            allVocab.Add(new WordItem("Salutations", 1, "Au revoir", "Goodbye", "Adios", "Sayonara", "\u3055\u3088\u3046\u306A\u3089", "wave"));
            allVocab.Add(new WordItem("Politesse", 1, "Merci", "Thank you", "Gracias", "Arigato", "\u3042\u308A\u304C\u3068\u3046", "heart"));
            allVocab.Add(new WordItem("Base", 1, "Oui", "Yes", "Si", "Hai", "\u306F\u3044", "check"));
            allVocab.Add(new WordItem("Base", 1, "Non", "No", "No", "Iie", "\u3044\u3044\u3048", "cross"));
            allVocab.Add(new WordItem("Politesse", 1, "S'il vous plait", "Please", "Por favor", "Onegaishimasu", "\u304A\u9858\u3044\u3057\u307E\u3059", "star"));

            allVocab.Add(new WordItem("Survie", 2, "Eau", "Water", "Agua", "Mizu", "\u6C34", "water"));
            allVocab.Add(new WordItem("Survie", 2, "Nourriture", "Food", "Comida", "Tabemono", "\u98DF\u3079\u7269", "food"));
            allVocab.Add(new WordItem("Orientation", 2, "Ou est... ?", "Where is...?", "Donde esta...?", "Doko desu ka?", "\u3069\u3053\u3067\u3059\u304B\uFF1F", "compass"));
            allVocab.Add(new WordItem("Shopping", 2, "Combien ?", "How much?", "Cuanto cuesta?", "Ikura desu ka?", "\u3044\u304F\u3089\u3067\u3059\u304B\uFF1F", "coin"));
            allVocab.Add(new WordItem("Survie", 2, "Aide !", "Help!", "Ayuda!", "Tasukete!", "\u52A9\u3051\u3066\uFF01", "alert"));
            allVocab.Add(new WordItem("Nombres", 2, "Un - Deux - Trois", "One - Two - Three", "Uno - Dos - Tres", "Ichi - Ni - San", "\u4E00 \u30FB \u4E8C \u30FB \u4E09", "numbers"));

            allVocab.Add(new WordItem("Temps", 3, "Aujourd'hui", "Today", "Hoy", "Kyo", "\u4ECA\u65E5", "clock"));
            allVocab.Add(new WordItem("Temps", 3, "Demain", "Tomorrow", "Manana", "Ashita", "\u660E\u65E5", "calendar"));
            allVocab.Add(new WordItem("Voyage", 3, "Gare / Train", "Train station", "Estacion", "Eki", "\u99C5", "train"));
            allVocab.Add(new WordItem("Voyage", 3, "Hotel", "Hotel", "Hotel", "Hoteru", "\u30DB\u30C6\u30EB", "hotel"));
            allVocab.Add(new WordItem("Social", 3, "Je ne comprends pas", "I don't understand", "No entiendo", "Wakarimasen", "\u308F\u304B\u308A\u307E\u305B\u3093", "question"));
            allVocab.Add(new WordItem("Social", 3, "Parlez-vous anglais ?", "Do you speak English?", "Hablas ingles?", "Eigo ga hanasemasu ka?", "\u82F1\u8A9E\u304C\u8A71\u305B\u307E\u3059\u304B\uFF1F", "chat"));

            List<LessonRow> frLessons = new List<LessonRow>();
            frLessons.Add(new LessonRow("1. Articles (Le / La / Un)", "REGLE D'OR : MASCULIN vs FEMININ",
                "En francais, chaque nom a un genre. 'Un / Le' pour le masculin, 'Une / La' pour le feminin.",
                new string[] { "Masc. Defini", "Fem. Defini", "Devant Voyelle", "Masc. Indefini", "Fem. Indefini" },
                new string[] { "LE", "LA", "L'", "UN", "UNE" },
                new string[] { "Le livre", "La table", "L'eau", "Un ami", "Une pomme" }, Color.FromArgb(116, 165, 252)));
            frLessons.Add(new LessonRow("2. Verbe ETRE (Present)", "CONJUGAISON ESSENTIELLE : ETRE",
                "Indispensable pour se presenter, dire sa nationalite ou son etat.",
                new string[] { "Je", "Tu", "Il / Elle", "Nous", "Vous" },
                new string[] { "SUIS", "ES", "EST", "SOMMES", "ETES" },
                new string[] { "Je suis pret", "Tu es ici", "Il est la", "Nous sommes", "Vous etes" }, Color.FromArgb(110, 231, 183)));
            frLessons.Add(new LessonRow("3. Verbe AVOIR (Present)", "CONJUGAISON ESSENTIELLE : AVOIR",
                "Utilise pour l'age, la possession, la faim ou la soif.",
                new string[] { "J'", "Tu", "Il / Elle", "Nous", "Vous" },
                new string[] { "AI", "AS", "A", "AVONS", "AVEZ" },
                new string[] { "J'ai faim", "Tu as soif", "Il a 20 ans", "Nous avons", "Vous avez" }, Color.FromArgb(252, 196, 112)));
            frLessons.Add(new LessonRow("4. Mots Questions Cles", "POSER UNE QUESTION SIMPLEMENT",
                "Place ces 5 mots interrogatifs en debut de phrase pour tout demander.",
                new string[] { "Lieu", "Temps", "Prix", "Identite", "Raison" },
                new string[] { "OU ?", "QUAND ?", "COMBIEN ?", "QUI ?", "POURQUOI ?" },
                new string[] { "Ou est la gare ?", "Quand ?", "Combien ?", "Qui est-ce ?", "Pourquoi ?" }, Color.FromArgb(192, 132, 252)));
            frLessons.Add(new LessonRow("5. Sons Nasaux (ON AN IN)", "PRONONCIATION FRANCAISE SPECIFIQUE",
                "En francais, voyelle + N/M se prononce par le nez sans appuyer le N.",
                new string[] { "Son [on]", "Son [an]", "Son [in]", "Son [ou]", "Son [oi]" },
                new string[] { "ON / OM", "AN / EN", "IN / AIN", "OU", "OI" },
                new string[] { "Bonjour", "Manger", "Train", "Beaucoup", "Merci (Toi)" }, Color.FromArgb(244, 114, 182)));
            langLessons[0] = frLessons;

            List<LessonRow> enLessons = new List<LessonRow>();
            enLessons.Add(new LessonRow("1. Pronoms Sujets (I, YOU...)", "REGLE SIMPLE : LES PRONOMS ANGLAIS",
                "En anglais, pas de distinction masculin/feminin sur 'They' ou 'You'. 'I' prend toujours une majuscule !",
                new string[] { "Moi", "Toi / Vous", "Lui", "Elle", "Eux / Elles" },
                new string[] { "I", "YOU", "HE", "SHE", "THEY" },
                new string[] { "I am", "You are", "He is", "She is", "They are" }, Color.FromArgb(251, 133, 148)));
            enLessons.Add(new LessonRow("2. Verbe TO BE (Am / Is / Are)", "3 FORMES SEULEMENT POUR TOUT CONJUGUER",
                "Contrairement au francais (6 formes), le verbe TO BE n'a que 3 formes au present !",
                new string[] { "I", "He / She / It", "You", "We", "They" },
                new string[] { "AM", "IS", "ARE", "ARE", "ARE" },
                new string[] { "I am happy", "She is here", "You are fast", "We are ready", "They are nice" }, Color.FromArgb(116, 165, 252)));
            enLessons.Add(new LessonRow("3. Les 5 WH- Questions", "LA REGLE DES MOTS EN 'WH-'",
                "Presque tous les mots interrogatifs anglais commencent par WH-.",
                new string[] { "Quoi ?", "Ou ?", "Quand ?", "Qui ?", "Pourquoi ?" },
                new string[] { "WHAT", "WHERE", "WHEN", "WHO", "WHY" },
                new string[] { "What is it?", "Where is it?", "When?", "Who are you?", "Why?" }, Color.FromArgb(110, 231, 183)));
            enLessons.Add(new LessonRow("4. Verbes Survie (Want, Go...)", "CONSTRUIRE UNE PHRASE EN 3 SECONDES",
                "Ajoute simplement 'I want to...' + un de ces verbes pour exprimer tes besoins.",
                new string[] { "Aller", "Manger", "Boire", "Acheter", "Aider" },
                new string[] { "GO", "EAT", "DRINK", "BUY", "HELP" },
                new string[] { "Go there", "Eat food", "Drink water", "Buy ticket", "Help me" }, Color.FromArgb(252, 196, 112)));
            enLessons.Add(new LessonRow("5. Prepositions (In, On, At)", "SE REPERER DANS L'ESPACE ET LE TEMPS",
                "IN = a l'interieur, ON = sur une surface, AT = un point precis.",
                new string[] { "Dans", "Sur", "A (lieu precis)", "Avec", "Pour" },
                new string[] { "IN", "ON", "AT", "WITH", "FOR" },
                new string[] { "In Paris", "On the table", "At the station", "With you", "For me" }, Color.FromArgb(192, 132, 252)));
            langLessons[1] = enLessons;

            List<LessonRow> esLessons = new List<LessonRow>();
            esLessons.Add(new LessonRow("1. Voyelles Pures (A E I O U)", "REGLE D'OR : TOUT SE PRONONCE COMME CA S'ECRIT",
                "En espagnol, il n'y a aucune lettre muette (sauf H). Chaque voyelle a un son unique et clair.",
                new string[] { "A ouvert", "E comme 'e'", "I comme 'i'", "O ouvert", "U comme 'ou'" },
                new string[] { "A", "E", "I", "O", "U" },
                new string[] { "Agua (Eau)", "Leche (Lait)", "Si (Oui)", "Hola (Salut)", "Uno (Un)" }, Color.FromArgb(252, 196, 112)));
            esLessons.Add(new LessonRow("2. Genre (-O / -A)", "RECONNAITRE LE MASCULIN ET FEMININ",
                "Astuce rapide : 95% des mots finissant par -O sont masculins (El), et par -A sont feminins (La).",
                new string[] { "Masc. (-O)", "Fem. (-A)", "Le (Defini)", "La (Defini)", "Un / Une" },
                new string[] { "CHICO", "CHICA", "EL", "LA", "UN / UNA" },
                new string[] { "El libro", "La casa", "El tren", "La comida", "Un cafe" }, Color.FromArgb(251, 133, 148)));
            esLessons.Add(new LessonRow("3. Verbe SER vs ESTAR", "LES DEUX VERBES 'ETRE' EN ESPAGNOL",
                "SER = identite permanente (Yo soy). ESTAR = lieu ou emotion temporaire (Estoy aqui).",
                new string[] { "Je suis (Id.)", "Tu es (Id.)", "Il est (Id.)", "Je suis (Lieu)", "Ou est... ?" },
                new string[] { "SOY", "ERES", "ES", "ESTOY", "ESTA" },
                new string[] { "Soy Alex", "Eres amigo", "Es bueno", "Estoy bien", "Donde esta?" }, Color.FromArgb(110, 231, 183)));
            esLessons.Add(new LessonRow("4. Questions (Que, Donde...)", "POSER DES QUESTIONS EN ESPAGNOL",
                "En espagnol, on met un point d'interrogation inverse au debut (¿) et normal a la fin (?).",
                new string[] { "Quoi ?", "Ou ?", "Combien ?", "Quand ?", "Comment ?" },
                new string[] { "QUE", "DONDE", "CUANTO", "CUANDO", "COMO" },
                new string[] { "¿Que es?", "¿Donde esta?", "¿Cuanto cuesta?", "¿Cuando?", "¿Como estas?" }, Color.FromArgb(116, 165, 252)));
            esLessons.Add(new LessonRow("5. Politesse & Survie", "LES 5 EXPRESSIONS INDISPENSABLES",
                "Avec ces 5 mots, tu peux voyager partout en Espagne et Amerique Latine.",
                new string[] { "Bonjour", "Merci", "S'il vous plait", "Pardon", "Au revoir" },
                new string[] { "HOLA", "GRACIAS", "POR FAVOR", "PERDON", "ADIOS" },
                new string[] { "Hola amigo", "Muchas gracias", "Agua por favor", "Perdon...", "Adios" }, Color.FromArgb(192, 132, 252)));
            langLessons[2] = esLessons;

            List<LessonRow> jpLessons = new List<LessonRow>();
            jpLessons.Add(new LessonRow("Voyelles (A I U E O)", "LA REGLE SIMPLE : A - I - U (ou) - E - O",
                "En japonais, toutes les syllabes suivent cet ordre fixe de 5 voyelles. Clique pour pratiquer !",
                new string[] { "Voyelle A", "Voyelle I", "Voyelle U", "Voyelle E", "Voyelle O" },
                new string[] { "\u3042", "\u3044", "\u3046", "\u3048", "\u304A" },
                new string[] { "A", "I", "U (ou)", "E", "O" }, Color.FromArgb(232, 138, 204)));
            jpLessons.Add(new LessonRow("Ligne K (KA KI KU KE KO)", "CONSONNE K + A I U E O",
                "Ajoute simplement le son K devant A-I-U-E-O : KA, KI, KU (kou), KE, KO.",
                new string[] { "K + A", "K + I", "K + U", "K + E", "K + O" },
                new string[] { "\u304B", "\u304D", "\u304F", "\u3051", "\u3053" },
                new string[] { "KA", "KI", "KU (kou)", "KE", "KO" }, Color.FromArgb(116, 165, 252)));
            jpLessons.Add(new LessonRow("Ligne S (SA SHI SU SE SO)", "CONSONNE S + A I U E O",
                "Attention : SI devient SHI (\u3057). Le reste suit la regle : SA, SHI, SU (sou), SE, SO.",
                new string[] { "S + A", "S + I (Shi)", "S + U", "S + E", "S + O" },
                new string[] { "\u3055", "\u3057", "\u3059", "\u305B", "\u305D" },
                new string[] { "SA", "SHI", "SU (sou)", "SE", "SO" }, Color.FromArgb(110, 231, 183)));
            jpLessons.Add(new LessonRow("Ligne T (TA CHI TSU TE TO)", "CONSONNE T + A I U E O",
                "2 particularites : TI devient CHI (\u3061) et TU devient TSU (\u3064). Ensuite TE, TO.",
                new string[] { "T + A", "T + I (Chi)", "T + U (Tsu)", "T + E", "T + O" },
                new string[] { "\u305F", "\u3061", "\u3064", "\u3066", "\u3068" },
                new string[] { "TA", "CHI", "TSU (tsou)", "TE", "TO" }, Color.FromArgb(252, 196, 112)));
            jpLessons.Add(new LessonRow("Ligne N (NA NI NU NE NO)", "CONSONNE N + A I U E O",
                "100% regulier : NA, NI, NU (nou), NE, NO.",
                new string[] { "N + A", "N + I", "N + U", "N + E", "N + O" },
                new string[] { "\u306A", "\u306B", "\u306C", "\u306D", "\u306E" },
                new string[] { "NA", "NI", "NU (nou)", "NE", "NO" }, Color.FromArgb(192, 132, 252)));
            jpLessons.Add(new LessonRow("Ligne H (HA HI FU HE HO)", "CONSONNE H + A I U E O",
                "HU se prononce FU (\u3075) en soufflant doucement. HA, HI, FU, HE, HO.",
                new string[] { "H + A", "H + I", "H + U (Fu)", "H + E", "H + O" },
                new string[] { "\u306F", "\u3072", "\u3075", "\u3078", "\u307B" },
                new string[] { "HA", "HI", "FU (fou)", "HE", "HO" }, Color.FromArgb(251, 133, 148)));
            jpLessons.Add(new LessonRow("Ligne M (MA MI MU ME MO)", "CONSONNE M + A I U E O",
                "100% regulier : MA, MI, MU (mou), ME, MO (ex: Tabemono = nourriture).",
                new string[] { "M + A", "M + I", "M + U", "M + E", "M + O" },
                new string[] { "\u307E", "\u307F", "\u3080", "\u3081", "\u3082" },
                new string[] { "MA", "MI", "MU (mou)", "ME", "MO" }, Color.FromArgb(103, 232, 249)));
            langLessons[3] = jpLessons;
        }

        private void FilterVocab() {
            activeVocab.Clear();
            int i;
            for (i = 0; i < allVocab.Count; i++) {
                if (tierFilter == 0 || allVocab[i].Tier == tierFilter) activeVocab.Add(allVocab[i]);
            }
            if (activeVocab.Count == 0) activeVocab.AddRange(allVocab);
            currentWordIdx = 0;
        }

        private string GetWordInline(WordItem w, int langIdx) {
            if (langIdx == 0) return w.Fr;
            if (langIdx == 1) return w.En;
            if (langIdx == 2) return w.Es;
            return w.JpRomaji + " [" + w.JpKana + "]";
        }

        private void LayoutUI() {
            int w = this.ClientSize.Width;
            int h = this.ClientSize.Height;

            int panelW = Math.Min(980, w - 60);
            int panelX = (w - panelW) / 2;
            int startY = Math.Max(78, (h - 620) / 2);

            int cardGap = 16;
            int langCardW = (panelW - cardGap * 3) / 4;
            int i;
            for (i = 0; i < 4; i++) {
                rectCfgTarget[i] = new Rectangle(panelX + i * (langCardW + cardGap), startY + 86, langCardW, 104);
                rectCfgSource[i] = new Rectangle(panelX + i * (langCardW + cardGap), startY + 234, langCardW, 40);
            }

            int diffGap = 16;
            int diffW = (panelW - diffGap * 2) / 3;
            for (i = 0; i < 3; i++) {
                rectCfgDiff[i] = new Rectangle(panelX + i * (diffW + diffGap), startY + 314, diffW, 42);
            }

            int optY = startY + 370;
            rectCfgDurationMinus = new Rectangle(panelX, optY, 42, 40);
            rectCfgDurationPlus = new Rectangle(panelX + 190, optY, 42, 40);
            rectCfgSound = new Rectangle(panelX + 242, optY, 165, 40);
            rectCfgFullscreen = new Rectangle(panelX + 415, optY, 185, 40);
            rectCfgWinDict = new Rectangle(panelX + 608, optY, 192, 40);
            rectCfgResetXP = new Rectangle(panelX + panelW - 168, optY, 168, 40);

            rectCfgStart = new Rectangle(w / 2 - 245, startY + 432, 490, 56);
            rectCfgQuit = new Rectangle(w - 135, 16, 112, 40);

            rectBtnMode1 = new Rectangle(20, 16, 150, 42);
            rectBtnMode2 = new Rectangle(178, 16, 195, 42);
            rectBtnMode3 = new Rectangle(381, 16, 140, 42);
            rectBtnMode4 = new Rectangle(529, 16, 180, 42);

            rectBtnCfgOpen = new Rectangle(w - 285, 16, 145, 42);
            rectBtnExit = new Rectangle(w - 130, 16, 106, 42);

            int subY = 72;
            rectBtnSrc = new Rectangle(20, subY, 200, 36);
            rectBtnTgt = new Rectangle(228, subY, 215, 36);
            rectBtnLvl = new Rectangle(451, subY, 185, 36);

            rectBtnNext = new Rectangle(w / 2 - 135, h - 72, 270, 50);
            rectBtnLessonToggle = new Rectangle(w / 2 - 190, h - 72, 380, 50);

            rectMapPrevPage = new Rectangle(30, h - 74, 210, 48);
            rectMapNextPage = new Rectangle(w - 240, h - 74, 210, 48);

            int rowStartX = 24;
            int rowStartY = 132;
            int rowW = Math.Min(275, w / 4);
            List<LessonRow> curList = langLessons.ContainsKey(tgtLangIdx) ? langLessons[tgtLangIdx] : langLessons[3];
            int rCount = Math.Max(1, curList.Count);
            int rowH = Math.Min(62, (h - 235) / rCount);
            int r;
            for (r = 0; r < 7; r++) {
                rectLessonRows[r] = new Rectangle(rowStartX, rowStartY + r * (rowH + 10), rowW, rowH);
            }
        }

        private void StartNewRound() {
            roundSolved = false;
            roundTransitionTimer = 0f;
            cardAnimScale = 0.85f;
            ResetQuestionTimer();

            if (useWindowsDictionary) {
                winDict.ActivateLanguageLayout(tgtLangIdx);
            }

            if (activeVocab.Count == 0) return;
            if (currentWordIdx >= activeVocab.Count) currentWordIdx = 0;
            currentWord = activeVocab[currentWordIdx];

            if (screenState == 1) {
                string correct = GetWordInline(currentWord, tgtLangIdx);
                List<string> opts = new List<string>();
                opts.Add(correct);
                int safety = 0;
                while (opts.Count < 4 && safety < 200) {
                    safety++;
                    string cand = GetWordInline(allVocab[rng.Next(allVocab.Count)], tgtLangIdx);
                    bool found = false;
                    int k;
                    for (k = 0; k < opts.Count; k++) if (opts[k] == cand) found = true;
                    if (!found) opts.Add(cand);
                }
                int m;
                for (m = 0; m < opts.Count; m++) {
                    int r = rng.Next(m, opts.Count);
                    string tmp = opts[m]; opts[m] = opts[r]; opts[r] = tmp;
                }

                bubbles.Clear();
                Color[] palette = new Color[] {
                    Color.FromArgb(116, 165, 252), // Pastel bleu ciel
                    Color.FromArgb(110, 231, 183), // Pastel menthe
                    Color.FromArgb(252, 196, 112), // Pastel peche
                    Color.FromArgb(232, 138, 204)  // Pastel rose-lilas
                };
                int i;
                for (i = 0; i < opts.Count; i++) {
                    BubbleTarget b = new BubbleTarget();
                    b.Index = i;
                    b.Label = opts[i];
                    b.BaseColor = palette[i % 4];
                    b.Phase = (float)(i * 1.4);
                    b.Scale = 0.2f;
                    b.State = 0;
                    bubbles.Add(b);
                }
                LayoutBubbles();
            }
        }

        private void LayoutBubbles() {
            int w = this.ClientSize.Width;
            int h = this.ClientSize.Height;
            int count = bubbles.Count;
            if (count == 0) return;
            float areaTop = h * 0.54f;
            float areaBottom = h - 95f;
            float centerY = (areaTop + areaBottom) / 2f;
            float spacing = (w - 140f) / count;
            float radius = Math.Min(110f, Math.Min(spacing * 0.42f, (areaBottom - areaTop) * 0.45f));

            int i;
            for (i = 0; i < count; i++) {
                bubbles[i].X = 70f + spacing * (i + 0.5f);
                bubbles[i].BaseY = centerY;
                bubbles[i].Y = centerY;
                bubbles[i].Radius = radius;
            }
        }

        private void OnKeyDownHandler(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Escape) {
                if (screenState != 0) {
                    screenState = 0;
                    LayoutUI();
                } else {
                    this.Close();
                }
            } else if (e.KeyCode == Keys.F11) {
                ToggleFullscreen();
            } else if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Right) && (screenState == 1 || screenState == 3)) {
                AdvanceCard();
            }
        }

        private void ToggleFullscreen() {
            startFullscreen = !startFullscreen;
            if (!startFullscreen) {
                this.FormBorderStyle = FormBorderStyle.Sizable;
                this.WindowState = FormWindowState.Normal;
                this.Size = new Size(1280, 768);
                this.StartPosition = FormStartPosition.CenterScreen;
            } else {
                this.FormBorderStyle = FormBorderStyle.None;
                this.WindowState = FormWindowState.Maximized;
            }
            SaveConfig();
            LayoutUI();
            if (screenState == 1) LayoutBubbles();
        }

        private void AdvanceCard() {
            currentWordIdx++;
            if (currentWordIdx >= activeVocab.Count) currentWordIdx = 0;
            StartNewRound();
        }

        private void OnMouseMoveHandler(object sender, MouseEventArgs e) {
            mousePos = e.Location;
            if (screenState == 4 && mapDragging) {
                int dx = e.X - lastDragPt.X;
                int dy = e.Y - lastDragPt.Y;
                mapYaw += dx * 0.008f;
                mapPitch = Math.Max(0.22f, Math.Min(1.05f, mapPitch + dy * 0.006f));
                lastDragPt = e.Location;
            }
        }

        private void OnMouseDownHandler(object sender, MouseEventArgs e) {
            if (e.Button != MouseButtons.Left) return;
            Point p = e.Location;

            if (screenState == 0) {
                if (rectCfgQuit.Contains(p)) { this.Close(); return; }

                int i;
                for (i = 0; i < 4; i++) {
                    if (rectCfgTarget[i].Contains(p)) {
                        tgtLangIdx = i;
                        if (srcLangIdx == tgtLangIdx) srcLangIdx = (tgtLangIdx == 0) ? 1 : 0;
                        if (useWindowsDictionary) winDict.ActivateLanguageLayout(tgtLangIdx);
                        lessonRowIdx = 0;
                        lessonQuizActive = false;
                        SpawnBurst(p.X, p.Y, langColors[i], 22, true);
                        PlaySfx(true);
                        SaveConfig();
                        return;
                    }
                    if (rectCfgSource[i].Contains(p)) {
                        if (i != tgtLangIdx) {
                            srcLangIdx = i;
                            SpawnBurst(p.X, p.Y, Color.FromArgb(125, 211, 252), 14, false);
                            SaveConfig();
                        }
                        return;
                    }
                }

                for (i = 0; i < 3; i++) {
                    if (rectCfgDiff[i].Contains(p)) {
                        difficultyIdx = i;
                        ResetQuestionTimer();
                        SpawnBurst(p.X, p.Y, diffColors[i], 24, true);
                        PlaySfx(true);
                        SaveConfig();
                        return;
                    }
                }

                if (rectCfgDurationMinus.Contains(p)) {
                    if (sessionMinutes > 5) sessionMinutes -= 5;
                    secondsLeft = sessionMinutes * 60;
                    SaveConfig();
                    return;
                }
                if (rectCfgDurationPlus.Contains(p)) {
                    if (sessionMinutes < 120) sessionMinutes += 5;
                    secondsLeft = sessionMinutes * 60;
                    SaveConfig();
                    return;
                }
                if (rectCfgSound.Contains(p)) {
                    soundEnabled = !soundEnabled;
                    if (soundEnabled) PlaySfx(true);
                    SaveConfig();
                    return;
                }
                if (rectCfgFullscreen.Contains(p)) {
                    ToggleFullscreen();
                    return;
                }
                if (rectCfgWinDict.Contains(p)) {
                    useWindowsDictionary = !useWindowsDictionary;
                    if (useWindowsDictionary) {
                        winDict.LoadWindowsDictionaries();
                        winDict.ActivateLanguageLayout(tgtLangIdx);
                        PlaySfx(true);
                    }
                    SaveConfig();
                    return;
                }
                if (rectCfgResetXP.Contains(p)) {
                    totalXP = 0;
                    score = 0;
                    combo = 0;
                    currentLevel = 1;
                    highestLevel = 1;
                    questionsInLevel = 0;
                    mapPage = 0;
                    SaveConfig();
                    AddFloatingText("Chap. 1 - Niv. 1 reinitialise", p.X, p.Y - 20f, Color.FromArgb(252, 196, 112));
                    return;
                }
                if (rectCfgStart.Contains(p)) {
                    secondsLeft = sessionMinutes * 60;
                    lessonRowIdx = 0;
                    lessonQuizActive = false;
                    screenState = 1;
                    LayoutUI();
                    StartNewRound();
                    SpawnConfetti(this.ClientSize.Width / 2f, this.ClientSize.Height / 2f, 50);
                    PlaySfx(true);
                    return;
                }
                return;
            }

            if (rectBtnExit.Contains(p)) { this.Close(); return; }
            if (rectBtnCfgOpen.Contains(p)) { screenState = 0; LayoutUI(); return; }

            if (rectBtnMode1.Contains(p)) { screenState = 1; LayoutUI(); StartNewRound(); return; }
            if (rectBtnMode2.Contains(p)) { screenState = 2; lessonQuizActive = false; LayoutUI(); return; }
            if (rectBtnMode3.Contains(p)) { screenState = 3; LayoutUI(); StartNewRound(); return; }
            if (rectBtnMode4.Contains(p)) { screenState = 4; LayoutUI(); return; }

            if (screenState == 1 || screenState == 3) {
                if (rectBtnSrc.Contains(p)) {
                    srcLangIdx = (srcLangIdx + 1) % 4;
                    if (srcLangIdx == tgtLangIdx) srcLangIdx = (srcLangIdx + 1) % 4;
                    SaveConfig();
                    StartNewRound();
                    return;
                }
                if (rectBtnTgt.Contains(p)) {
                    tgtLangIdx = (tgtLangIdx + 1) % 4;
                    if (tgtLangIdx == srcLangIdx) tgtLangIdx = (tgtLangIdx + 1) % 4;
                    lessonRowIdx = 0;
                    SaveConfig();
                    StartNewRound();
                    return;
                }
                if (rectBtnLvl.Contains(p)) {
                    tierFilter = (tierFilter + 1) % 4;
                    FilterVocab();
                    StartNewRound();
                    return;
                }
                if (rectBtnNext.Contains(p)) {
                    AdvanceCard();
                    return;
                }
            }

            if (screenState == 1 && !roundSolved) {
                int i;
                for (i = 0; i < bubbles.Count; i++) {
                    BubbleTarget b = bubbles[i];
                    float dx = p.X - b.X;
                    float dy = p.Y - b.Y;
                    if (dx * dx + dy * dy <= b.Radius * b.Radius) {
                        string correct = GetWordInline(currentWord, tgtLangIdx);
                        if (b.Label == correct) {
                            roundSolved = true;
                            b.State = 1;
                            b.Scale = 1.25f;
                            roundTransitionTimer = 1.05f;
                            PlaySfx(true);
                            SpawnBurst(b.X, b.Y, Color.FromArgb(110, 231, 183), 38, true);
                            RecordCorrectAnswer(b.X, b.Y - b.Radius * 0.4f, 20);
                        } else if (b.State == 0) {
                            b.State = 2;
                            RecordWrongAnswer(b.X, b.Y - 20f, "Mauvaise bulle");
                        }
                        return;
                    }
                }
            }

            if (screenState == 2) {
                List<LessonRow> curLessons = langLessons.ContainsKey(tgtLangIdx) ? langLessons[tgtLangIdx] : langLessons[3];
                int r;
                for (r = 0; r < curLessons.Count; r++) {
                    if (rectLessonRows[r].Contains(p)) {
                        lessonRowIdx = r;
                        if (lessonQuizActive) lessonColTarget = rng.Next(5);
                        SpawnBurst(p.X, p.Y, curLessons[r].ThemeColor, 15, true);
                        return;
                    }
                }
                if (rectBtnLessonToggle.Contains(p)) {
                    lessonQuizActive = !lessonQuizActive;
                    if (lessonQuizActive) lessonColTarget = rng.Next(5);
                    return;
                }

                int w = this.ClientSize.Width;
                int h = this.ClientSize.Height;
                int gridX = 325;
                int gridW = w - gridX - 40;
                int tileW = Math.Min(185, (gridW - 80) / 5);
                int tileH = Math.Min(235, (int)(h * 0.36f));
                int startX = gridX + (gridW - (tileW * 5 + 20 * 4)) / 2;
                int startY = (int)(h * 0.36f);

                if (lessonRowIdx >= curLessons.Count) lessonRowIdx = 0;
                LessonRow row = curLessons[lessonRowIdx];

                int c;
                for (c = 0; c < 5; c++) {
                    Rectangle tileRect = new Rectangle(startX + c * (tileW + 20), startY, tileW, tileH);
                    if (tileRect.Contains(p)) {
                        float cx = tileRect.X + tileRect.Width / 2f;
                        float cy = tileRect.Y + tileRect.Height / 2f;
                        if (!lessonQuizActive) {
                            SpawnBurst(cx, cy, row.ThemeColor, 26, true);
                            AddFloatingText(row.CardMain[c] + " -> " + row.CardBottom[c], cx, tileRect.Y - 15f, Color.White);
                            PlaySfx(true);
                        } else {
                            if (c == lessonColTarget) {
                                SpawnBurst(cx, cy, Color.FromArgb(110, 231, 183), 40, true);
                                PlaySfx(true);
                                RecordCorrectAnswer(cx, tileRect.Y - 15f, 25);
                                int nextCol = rng.Next(5);
                                if (nextCol == lessonColTarget) nextCol = (nextCol + 1) % 5;
                                lessonColTarget = nextCol;
                            } else {
                                RecordWrongAnswer(cx, tileRect.Y - 15f, "C'etait " + row.CardTop[c]);
                            }
                        }
                        return;
                    }
                }
            }

            if (screenState == 4) {
                int chapStartLvl = (GetChapterNumber(currentLevel) - 1) * 100 + 1;
                int pageStartLvl = chapStartLvl + mapPage * 10;

                if (rectMapPrevPage.Contains(p)) {
                    if (mapPage > 0) mapPage--;
                    return;
                }
                if (rectMapNextPage.Contains(p)) {
                    if (mapPage < 9) mapPage++;
                    return;
                }

                int idx;
                for (idx = 0; idx < 10; idx++) {
                    int lvlNum = pageStartLvl + idx;
                    if (rectMapNodes[idx].Contains(p)) {
                        if (lvlNum <= highestLevel) {
                            currentLevel = lvlNum;
                            questionsInLevel = 0;
                            totalXP = (currentLevel - 1) * 100;
                            screenState = 1;
                            LayoutUI();
                            StartNewRound();
                            SpawnBurst(p.X, p.Y, Color.FromArgb(253, 224, 71), 30, true);
                            AddFloatingText("NIVEAU " + currentLevel + " (5 questions)", p.X, p.Y - 25f, Color.FromArgb(253, 224, 71));
                        } else {
                            RecordWrongAnswer(p.X, p.Y - 15f, "Niveau verrouille");
                        }
                        return;
                    }
                }

                mapDragging = true;
                lastDragPt = p;
            }
        }

        private void SpawnBurst(float x, float y, Color col, int count, bool sparkle) {
            int i;
            for (i = 0; i < count; i++) {
                double ang = rng.NextDouble() * Math.PI * 2.0;
                float spd = (float)(1.8 + rng.NextDouble() * 6.5);
                Particle pt = new Particle();
                pt.X = x; pt.Y = y;
                pt.VX = (float)Math.Cos(ang) * spd;
                pt.VY = (float)Math.Sin(ang) * spd - 1.8f;
                pt.Size = (float)(6 + rng.NextDouble() * 7);
                pt.MaxLife = (float)(0.5 + rng.NextDouble() * 0.45);
                pt.Life = pt.MaxLife;
                pt.Col = col;
                pt.IsSparkle = sparkle && (i % 3 == 0);
                particles.Add(pt);
            }
        }

        private void SpawnConfetti(float x, float y, int count) {
            Color[] cols = new Color[] {
                Color.FromArgb(253, 224, 71),
                Color.FromArgb(125, 211, 252),
                Color.FromArgb(244, 114, 182),
                Color.FromArgb(110, 231, 183),
                Color.FromArgb(252, 196, 112)
            };
            int i;
            for (i = 0; i < count; i++) {
                SpawnBurst(x + rng.Next(-220, 220), y + rng.Next(-120, 120), cols[i % cols.Length], 1, true);
            }
        }

        private void AddFloatingText(string txt, float x, float y, Color col) {
            FloatingText ft = new FloatingText();
            ft.Text = txt; ft.X = x; ft.Y = y; ft.VY = -1.4f; ft.Life = 1.3f; ft.Col = col;
            floatTexts.Add(ft);
        }

        private void OnAnimTick(object sender, EventArgs e) {
            float dt = 0.016f;
            globalTime += dt;
            if (shakeTime > 0f) shakeTime -= dt;
            if (cardAnimScale < 1.0f) {
                cardAnimScale += (1.0f - cardAnimScale) * 0.18f;
                if (1.0f - cardAnimScale < 0.005f) cardAnimScale = 1.0f;
            }

            if ((screenState == 1 || screenState == 2) && difficultyIdx >= 1 && !roundSolved) {
                float lim = GetQuestionTimeLimit();
                if (lim > 0f) {
                    levelQuestionTimer -= dt;
                    if (levelQuestionTimer <= 0f) {
                        levelQuestionTimer = lim;
                        RecordWrongAnswer(this.ClientSize.Width / 2f, this.ClientSize.Height / 2f, "Temps ecoule !");
                        if (screenState == 1) AdvanceCard();
                    }
                }
            }

            if (screenState == 1 && roundSolved && roundTransitionTimer > 0f) {
                roundTransitionTimer -= dt;
                if (roundTransitionTimer <= 0f) AdvanceCard();
            }

            int i;
            for (i = 0; i < bubbles.Count; i++) {
                BubbleTarget b = bubbles[i];
                b.Y = b.BaseY + (float)Math.Sin(globalTime * 2.4f + b.Phase) * 8f;
                float targetScale = 1.0f;
                float dx = mousePos.X - b.X;
                float dy = mousePos.Y - b.Y;
                if (dx * dx + dy * dy <= b.Radius * b.Radius && b.State == 0) targetScale = 1.08f;
                if (b.State == 1) targetScale = 1.18f;
                b.Scale += (targetScale - b.Scale) * 0.2f;
            }

            for (i = particles.Count - 1; i >= 0; i--) {
                Particle pt = particles[i];
                pt.X += pt.VX;
                pt.Y += pt.VY;
                pt.VY += 0.18f;
                pt.Life -= dt;
                if (pt.Life <= 0f) particles.RemoveAt(i);
            }

            for (i = floatTexts.Count - 1; i >= 0; i--) {
                FloatingText ft = floatTexts[i];
                ft.Y += ft.VY;
                ft.Life -= dt;
                if (ft.Life <= 0f) floatTexts.RemoveAt(i);
            }

            this.Invalidate();
        }

        private void DrawSoftCloud(Graphics g, float x, float y, float scale, Color col) {
            using (SolidBrush cb = new SolidBrush(col)) {
                g.FillEllipse(cb, x - 48 * scale, y - 14 * scale, 56 * scale, 34 * scale);
                g.FillEllipse(cb, x - 20 * scale, y - 26 * scale, 64 * scale, 46 * scale);
                g.FillEllipse(cb, x + 16 * scale, y - 12 * scale, 52 * scale, 32 * scale);
            }
        }

        protected override void OnPaint(PaintEventArgs e) {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int w = this.ClientSize.Width;
            int h = this.ClientSize.Height;

            if (shakeTime > 0f) {
                float sx = (float)(Math.Sin(globalTime * 75f) * 8f * shakeTime);
                g.TranslateTransform(sx, 0);
            }

            // Ambiance cosy crepuscule chill (lavande, indigo doux & peche)
            Color bgTop = (difficultyIdx == 2) ? Color.FromArgb(44, 24, 46) : ((difficultyIdx == 1) ? Color.FromArgb(43, 30, 42) : Color.FromArgb(26, 32, 66));
            Color bgBot = (difficultyIdx == 2) ? Color.FromArgb(88, 36, 62) : ((difficultyIdx == 1) ? Color.FromArgb(86, 48, 52) : Color.FromArgb(56, 46, 98));

            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), bgTop, bgBot, 60f)) {
                g.FillRectangle(bg, 0, 0, w, h);
            }

            // Bulles pastel & petits nuages flottants chill
            using (SolidBrush orb1 = new SolidBrush(Color.FromArgb(24, 165, 243, 252)))
            using (SolidBrush orb2 = new SolidBrush(Color.FromArgb(24, 244, 168, 212))) {
                float ox1 = (float)(w * 0.16 + Math.Cos(globalTime * 0.35) * 45);
                float oy1 = (float)(h * 0.32 + Math.Sin(globalTime * 0.28) * 32);
                g.FillEllipse(orb1, ox1 - 220, oy1 - 220, 440, 440);

                float ox2 = (float)(w * 0.84 + Math.Sin(globalTime * 0.32) * 45);
                float oy2 = (float)(h * 0.68 + Math.Cos(globalTime * 0.40) * 32);
                g.FillEllipse(orb2, ox2 - 250, oy2 - 250, 500, 500);
            }

            Color cloudCol = Color.FromArgb(22, 255, 255, 255);
            DrawSoftCloud(g, (float)((w * 0.12 + globalTime * 14) % (w + 180)) - 90f, h * 0.18f, 1.0f, cloudCol);
            DrawSoftCloud(g, (float)((w * 0.65 + globalTime * 10) % (w + 200)) - 100f, h * 0.84f, 1.15f, cloudCol);

            if (screenState == 0) {
                DrawConfigurationScreen(g, w, h);
            } else {
                DrawTopHUD(g, w);
                if (screenState == 1) DrawArcadeVocabMode(g, w, h);
                else if (screenState == 2) DrawLessonMode(g, w, h);
                else if (screenState == 3) DrawStudyCardsMode(g, w, h);
                else DrawSimulated3DMapMode(g, w, h);
            }

            int i;
            for (i = 0; i < particles.Count; i++) {
                Particle pt = particles[i];
                int alpha = (int)Math.Max(0, Math.Min(255, (pt.Life / pt.MaxLife) * 255));
                using (SolidBrush pb = new SolidBrush(Color.FromArgb(alpha, pt.Col))) {
                    if (pt.IsSparkle) {
                        float r = pt.Size * 0.65f;
                        PointF[] star = new PointF[] {
                            new PointF(pt.X, pt.Y - r * 1.4f),
                            new PointF(pt.X + r * 0.45f, pt.Y - r * 0.45f),
                            new PointF(pt.X + r * 1.4f, pt.Y),
                            new PointF(pt.X + r * 0.45f, pt.Y + r * 0.45f),
                            new PointF(pt.X, pt.Y + r * 1.4f),
                            new PointF(pt.X - r * 0.45f, pt.Y + r * 0.45f),
                            new PointF(pt.X - r * 1.4f, pt.Y),
                            new PointF(pt.X - r * 0.45f, pt.Y - r * 0.45f)
                        };
                        g.FillPolygon(pb, star);
                    } else {
                        g.FillEllipse(pb, pt.X - pt.Size / 2f, pt.Y - pt.Size / 2f, pt.Size, pt.Size);
                    }
                }
            }

            using (Font fFloat = new Font("Segoe UI", 14.5f, FontStyle.Bold)) {
                for (i = 0; i < floatTexts.Count; i++) {
                    FloatingText ft = floatTexts[i];
                    int alpha = (int)Math.Max(0, Math.Min(255, ft.Life * 255));
                    SizeF sz = g.MeasureString(ft.Text, fFloat);
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(alpha, ft.Col))) {
                        g.DrawString(ft.Text, fFloat, sb, ft.X - sz.Width / 2f, ft.Y);
                    }
                }
            }
        }

        private void DrawConfigurationScreen(Graphics g, int w, int h) {
            DrawPillButton(g, rectCfgQuit, "QUITTER [ESC]", false, Color.FromArgb(244, 114, 152));

            int panelW = Math.Min(980, w - 60);
            int panelX = (w - panelW) / 2;
            int startY = Math.Max(78, (h - 620) / 2);

            Rectangle mainCard = new Rectangle(panelX - 24, startY - 24, panelW + 48, 555);
            DrawRoundedBox(g, mainCard, 32, Color.FromArgb(228, 39, 44, 82), Color.FromArgb(140, 196, 181, 253), 2);

            int chap = GetChapterNumber(currentLevel);
            int lvlInChap = GetLevelInChapter(currentLevel);

            using (Font fHeader = new Font("Segoe UI", 20, FontStyle.Bold))
            using (Font fSub = new Font("Segoe UI", 11, FontStyle.Bold))
            using (Font fSec = new Font("Segoe UI", 10, FontStyle.Bold))
            using (SolidBrush bWhite = new SolidBrush(Color.FromArgb(248, 250, 252)))
            using (SolidBrush bPastelBlue = new SolidBrush(Color.FromArgb(147, 197, 253)))
            using (SolidBrush bPastelGold = new SolidBrush(Color.FromArgb(253, 224, 71))) {
                g.DrawString("LANGUE EXPRESS 30  •  EDITION CHILL & MIGNON (WIN 7->11)", fHeader, bWhite, panelX, startY - 6);

                string progStr = string.Format("CHAPITRE {0}  •  NIVEAU {1} ({2}/100)  •  1 NIV = 5 Q  •  {3}",
                    chap, currentLevel, lvlInChap, useWindowsDictionary ? winDict.GetDictionaryInfo(tgtLangIdx) : "Dictionnaire interne");
                g.DrawString(progStr, fSub, bPastelGold, panelX, startY + 30);

                Rectangle chapBarBg = new Rectangle(panelX, startY + 54, panelW, 9);
                DrawRoundedBox(g, chapBarBg, 5, Color.FromArgb(24, 28, 58), Color.Transparent, 0);
                int fillW = Math.Max(14, (int)(panelW * (lvlInChap / 100.0)));
                DrawRoundedBox(g, new Rectangle(panelX, startY + 54, fillW, 9), 5, Color.FromArgb(253, 224, 71), Color.Transparent, 0);

                g.DrawString("1. LANGUE CIBLE (A APPRENDRE) :", fSec, bPastelBlue, panelX, startY + 67);
                g.DrawString("2. LANGUE DE DEPART (JE PARLE) :", fSec, bPastelBlue, panelX, startY + 210);
                g.DrawString("3. AMBIANCE DE JEU (NORMAL / HARDCORE / IMPOSSIBLE) :", fSec, bPastelBlue, panelX, startY + 290);
            }

            int i;
            for (i = 0; i < 4; i++) {
                Rectangle r = rectCfgTarget[i];
                bool selected = (i == tgtLangIdx);
                bool hover = r.Contains(mousePos);
                if (hover && !selected) r.Inflate(3, 3);

                Color accent = langColors[i];
                Color fill = selected ? accent : Color.FromArgb(235, 30, 35, 68);
                DrawRoundedBox(g, r, 22, fill, selected ? Color.White : accent, selected ? 3 : 2);

                Color txtCol = selected ? Color.FromArgb(24, 28, 58) : Color.White;
                Color subCol = selected ? Color.FromArgb(49, 46, 129) : Color.FromArgb(199, 210, 254);

                using (Font fCode = new Font("Segoe UI", 15, FontStyle.Bold))
                using (Font fName = new Font("Segoe UI", 12, FontStyle.Bold))
                using (Font fDesc = new Font("Segoe UI", 8.2f, FontStyle.Regular))
                using (SolidBrush bMain = new SolidBrush(txtCol))
                using (SolidBrush bSub = new SolidBrush(subCol)) {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center };
                    g.DrawString(langCodes[i], fCode, bMain, new RectangleF(r.X, r.Y + 9, r.Width, 26), sf);
                    g.DrawString(langNames[i], fName, bMain, new RectangleF(r.X, r.Y + 37, r.Width, 22), sf);
                    g.DrawString(langSubs[i], fDesc, bSub, new RectangleF(r.X + 6, r.Y + 62, r.Width - 12, 34), sf);
                }
            }

            for (i = 0; i < 4; i++) {
                Rectangle r = rectCfgSource[i];
                bool isSameAsTarget = (i == tgtLangIdx);
                bool selected = (i == srcLangIdx);
                Color col = isSameAsTarget ? Color.FromArgb(55, 62, 102) : (selected ? Color.FromArgb(125, 211, 252) : Color.FromArgb(76, 86, 138));
                string label = isSameAsTarget ? langNames[i] + " (Cible)" : langNames[i];
                DrawPillButton(g, r, label, selected && !isSameAsTarget, col);
            }

            string[] diffDescs = new string[] {
                "NORMAL (x1.0 • Chill sans chrono)",
                "HARDCORE (x1.5 • 10s • Erreur = -15 pts)",
                "IMPOSSIBLE (x2.0 • 5s • Erreur = Reset Niv.)"
            };
            for (i = 0; i < 3; i++) {
                DrawPillButton(g, rectCfgDiff[i], diffDescs[i], i == difficultyIdx, diffColors[i]);
            }

            DrawPillButton(g, rectCfgDurationMinus, "-5m", false, Color.FromArgb(129, 140, 248));
            Rectangle durBox = new Rectangle(rectCfgDurationMinus.Right + 6, rectCfgDurationMinus.Y, 136, 40);
            DrawRoundedBox(g, durBox, 16, Color.FromArgb(26, 30, 62), Color.FromArgb(165, 180, 252), 1);
            using (Font fDur = new Font("Segoe UI", 9, FontStyle.Bold))
            using (SolidBrush bW = new SolidBrush(Color.White)) {
                StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("Session : " + sessionMinutes + " min", fDur, bW, durBox, sf);
            }
            DrawPillButton(g, rectCfgDurationPlus, "+5m", false, Color.FromArgb(129, 140, 248));

            DrawPillButton(g, rectCfgSound, soundEnabled ? "Sons : ON" : "Sons : OFF", soundEnabled, Color.FromArgb(110, 231, 183));
            DrawPillButton(g, rectCfgFullscreen, startFullscreen ? "Plein ecran : ON" : "Fenetre : ON", startFullscreen, Color.FromArgb(125, 211, 252));
            DrawPillButton(g, rectCfgWinDict, useWindowsDictionary ? "Dict. Win : ON" : "Dict. Win : OFF", useWindowsDictionary, Color.FromArgb(216, 180, 254));
            DrawPillButton(g, rectCfgResetXP, "Reset Chap./Niv.", false, Color.FromArgb(244, 114, 152));

            DrawPillButton(g, rectCfgStart, "LANCER (" + langNames[tgtLangIdx].ToUpper() + " • " + diffNames[difficultyIdx].ToUpper() + ")  -->", true, diffColors[difficultyIdx]);
        }

        private void DrawTopHUD(Graphics g, int w) {
            DrawPillButton(g, rectBtnMode1, "1. BULLES 2D", screenState == 1, Color.FromArgb(116, 165, 252));
            DrawPillButton(g, rectBtnMode2, "2. LECONS (" + langCodes[tgtLangIdx] + ")", screenState == 2, langColors[tgtLangIdx]);
            DrawPillButton(g, rectBtnMode3, "3. CARTES", screenState == 3, Color.FromArgb(110, 231, 183));
            DrawPillButton(g, rectBtnMode4, "4. CARTE 3D (NIV.)", screenState == 4, Color.FromArgb(216, 180, 254));

            DrawPillButton(g, rectBtnCfgOpen, "CONFIG [ESC]", false, Color.FromArgb(165, 180, 252));
            DrawPillButton(g, rectBtnExit, "QUITTER", false, Color.FromArgb(244, 114, 152));

            int m = secondsLeft / 60;
            int s = secondsLeft - m * 60;
            int chap = GetChapterNumber(currentLevel);

            using (Font fHud = new Font("Segoe UI", 10f, FontStyle.Bold))
            using (SolidBrush bWhite = new SolidBrush(Color.FromArgb(248, 250, 252)))
            using (SolidBrush bGold = new SolidBrush(Color.FromArgb(253, 224, 71)))
            using (SolidBrush bDiff = new SolidBrush(diffColors[difficultyIdx])) {
                g.DrawString(string.Format("TEMPS : {0:D2}:{1:D2}  |  SCORE : {2}", m, s, score), fHud, bWhite, w - 530, 24);
                g.DrawString(string.Format("CHAP. {0}  |  NIV. {1}  |  QUEST. {2}/{3}", chap, currentLevel, questionsInLevel, QUESTIONS_PER_LEVEL), fHud, bGold, w - 530, 70);

                Rectangle qBarBg = new Rectangle(w - 530, 95, 210, 9);
                DrawRoundedBox(g, qBarBg, 5, Color.FromArgb(26, 30, 62), Color.Transparent, 0);
                int qW = Math.Max(8, (int)(210 * (questionsInLevel / (double)QUESTIONS_PER_LEVEL)));
                DrawRoundedBox(g, new Rectangle(w - 530, 95, qW, 9), 5, Color.FromArgb(110, 231, 183), Color.Transparent, 0);

                string diffInfo = diffNames[difficultyIdx].ToUpper();
                if (difficultyIdx >= 1) diffInfo += " (" + Math.Max(0, (int)Math.Ceiling(levelQuestionTimer)) + "s)";
                g.DrawString(diffInfo, fHud, bDiff, w - 305, 90);
            }

            if (screenState == 1 || screenState == 3) {
                DrawPillButton(g, rectBtnSrc, "Je parle : " + langNames[srcLangIdx], false, Color.FromArgb(99, 112, 168));
                DrawPillButton(g, rectBtnTgt, "J'apprends : " + langNames[tgtLangIdx], false, langColors[tgtLangIdx]);
                string[] lvlNames = new string[] { "Theme : Tous", "1 : Bases", "2 : Survie", "3 : Phrases" };
                DrawPillButton(g, rectBtnLvl, lvlNames[tierFilter], false, Color.FromArgb(125, 211, 252));
            }
        }

        private void DrawArcadeVocabMode(Graphics g, int w, int h) {
            if (currentWord == null) return;

            int cardW = Math.Min(680, w - 80);
            int cardH = (int)(h * 0.27f);
            int cx = w / 2;
            int cy = (int)(h * 0.30f);
            int rw = (int)(cardW * cardAnimScale);
            int rh = (int)(cardH * cardAnimScale);
            Rectangle cardRect = new Rectangle(cx - rw / 2, cy - rh / 2, rw, rh);

            DrawRoundedBox(g, cardRect, 28, Color.FromArgb(232, 39, 44, 82), diffColors[difficultyIdx], 3);

            int iconSize = Math.Min(106, rh - 36);
            Rectangle iconRect = new Rectangle(cardRect.X + 32, cardRect.Y + (rh - iconSize) / 2, iconSize, iconSize);
            DrawIllustration(g, currentWord.IconType, iconRect);

            int textX = iconRect.Right + 28;
            int textW = cardRect.Right - textX - 24;

            using (Font fCat = new Font("Segoe UI", 10, FontStyle.Bold))
            using (Font fWord = new Font("Segoe UI", 23, FontStyle.Bold))
            using (Font fHint = new Font("Segoe UI", 9.5f, FontStyle.Italic))
            using (SolidBrush bCyan = new SolidBrush(Color.FromArgb(125, 211, 252)))
            using (SolidBrush bWhite = new SolidBrush(Color.FromArgb(248, 250, 252)))
            using (SolidBrush bGray = new SolidBrush(Color.FromArgb(199, 210, 254))) {
                string badge = "NIV. " + currentLevel + " (Quest. " + (questionsInLevel + 1) + "/5)  \u2022  " + currentWord.Category.ToUpper();
                g.DrawString(badge, fCat, bCyan, textX, cardRect.Y + 18);

                string mainQ = GetWordInline(currentWord, srcLangIdx);
                RectangleF wordBox = new RectangleF(textX, cardRect.Y + 44, textW, rh - 76);
                StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
                g.DrawString(mainQ, fWord, bWhite, wordBox, sf);

                string hintStr = "Choisis la bulle toute douce en " + langNames[tgtLangIdx];
                if (useWindowsDictionary) hintStr += "  •  " + winDict.GetDictionaryInfo(tgtLangIdx);
                g.DrawString(hintStr, fHint, bGray, textX, cardRect.Bottom - 30);
            }

            int i;
            for (i = 0; i < bubbles.Count; i++) {
                BubbleTarget b = bubbles[i];
                float r = b.Radius * b.Scale;
                Color fill = b.BaseColor;
                if (b.State == 1) fill = Color.FromArgb(110, 231, 183);
                else if (b.State == 2) fill = Color.FromArgb(136, 63, 92);

                RectangleF bRect = new RectangleF(b.X - r, b.Y - r, r * 2f, r * 2f);
                using (LinearGradientBrush gb = new LinearGradientBrush(bRect,
                    ControlPaint.Light(fill, 0.25f), ControlPaint.Dark(fill, 0.12f), 45f)) {
                    g.FillEllipse(gb, bRect);
                }

                // Reflet pastel mignon
                using (SolidBrush gloss = new SolidBrush(Color.FromArgb(105, 255, 255, 255))) {
                    g.FillEllipse(gloss, b.X - r * 0.55f, b.Y - r * 0.72f, r * 0.72f, r * 0.36f);
                }

                using (Pen ring = new Pen(Color.FromArgb(220, 255, 255, 255), b.State == 1 ? 4f : 2.5f)) {
                    g.DrawEllipse(ring, bRect);
                }

                Color bubTxtCol = (b.State == 2) ? Color.FromArgb(220, 255, 255, 255) : Color.FromArgb(24, 28, 58);
                using (Font fBub = new Font("Segoe UI", 12, FontStyle.Bold))
                using (SolidBrush bTxt = new SolidBrush(bubTxtCol)) {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    RectangleF txtRect = new RectangleF(b.X - r * 0.85f, b.Y - r * 0.75f, r * 1.7f, r * 1.5f);
                    g.DrawString(b.Label, fBub, bTxt, txtRect, sf);
                }
            }

            DrawPillButton(g, rectBtnNext, "PASSER / SUIVANT [ESPACE]", true, Color.FromArgb(76, 86, 138));
        }

        private void DrawLessonMode(Graphics g, int w, int h) {
            List<LessonRow> curLessons = langLessons.ContainsKey(tgtLangIdx) ? langLessons[tgtLangIdx] : langLessons[3];
            if (lessonRowIdx >= curLessons.Count) lessonRowIdx = 0;

            int r;
            for (r = 0; r < curLessons.Count; r++) {
                LessonRow row = curLessons[r];
                bool sel = (r == lessonRowIdx);
                DrawPillButton(g, rectLessonRows[r], row.Title, sel, row.ThemeColor);
            }

            int gridX = 325;
            int gridW = w - gridX - 40;
            LessonRow activeRow = curLessons[lessonRowIdx];

            Rectangle bannerRect = new Rectangle(gridX, 132, gridW, 112);
            DrawRoundedBox(g, bannerRect, 24, Color.FromArgb(228, 39, 44, 82), activeRow.ThemeColor, 2);

            using (Font fTitle = new Font("Segoe UI", 15, FontStyle.Bold))
            using (Font fSub = new Font("Segoe UI", 11.5f, FontStyle.Regular))
            using (SolidBrush bWhite = new SolidBrush(Color.FromArgb(248, 250, 252)))
            using (SolidBrush bAccent = new SolidBrush(activeRow.ThemeColor)) {
                if (!lessonQuizActive) {
                    g.DrawString("LECON " + langNames[tgtLangIdx].ToUpper() + " : " + activeRow.RuleBannerTitle, fTitle, bAccent, bannerRect.X + 24, bannerRect.Y + 16);
                    g.DrawString(activeRow.RuleBannerDesc, fSub, bWhite, new RectangleF(bannerRect.X + 24, bannerRect.Y + 50, bannerRect.Width - 48, 52));
                } else {
                    g.DrawString("MINI-JEU : TROUVE LA CARTE POUR  \u00AB " + activeRow.CardTop[lessonColTarget] + " \u00BB", fTitle, bAccent, bannerRect.X + 24, bannerRect.Y + 20);
                    g.DrawString("5 bonnes reponses = +1 Niveau !", fSub, bWhite, bannerRect.X + 24, bannerRect.Y + 60);
                }
            }

            int tileW = Math.Min(185, (gridW - 80) / 5);
            int tileH = Math.Min(235, (int)(h * 0.36f));
            int startX = gridX + (gridW - (tileW * 5 + 20 * 4)) / 2;
            int startY = (int)(h * 0.36f);

            int c;
            for (c = 0; c < 5; c++) {
                Rectangle tRect = new Rectangle(startX + c * (tileW + 20), startY, tileW, tileH);
                bool hover = tRect.Contains(mousePos);
                if (hover) tRect.Inflate(5, 5);

                DrawRoundedBox(g, tRect, 26, Color.FromArgb(238, 39, 44, 82), hover ? Color.White : activeRow.ThemeColor, hover ? 3 : 2);

                Rectangle topBadge = new Rectangle(tRect.X + 12, tRect.Y + 12, tRect.Width - 24, 30);
                DrawRoundedBox(g, topBadge, 15, activeRow.ThemeColor, Color.Transparent, 0);

                string mainFontName = (tgtLangIdx == 3) ? "MS Gothic" : "Segoe UI";
                int mainFontSize = (tgtLangIdx == 3) ? Math.Max(30, tileW / 3) : Math.Max(16, tileW / 8);

                using (Font fTop = new Font("Segoe UI", 9.5f, FontStyle.Bold))
                using (Font fMain = new Font(mainFontName, mainFontSize, FontStyle.Bold))
                using (Font fBot = new Font("Segoe UI", 11.5f, FontStyle.Bold))
                using (SolidBrush bDark = new SolidBrush(Color.FromArgb(24, 28, 58)))
                using (SolidBrush bWhite = new SolidBrush(Color.White))
                using (SolidBrush bLight = new SolidBrush(activeRow.ThemeColor)) {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    string topTxt = lessonQuizActive ? "?" : activeRow.CardTop[c];
                    g.DrawString(topTxt, fTop, bDark, topBadge, sf);

                    RectangleF mainBox = new RectangleF(tRect.X + 6, tRect.Y + 46, tRect.Width - 12, tRect.Height - 105);
                    g.DrawString(activeRow.CardMain[c], fMain, bWhite, mainBox, sf);

                    RectangleF botBox = new RectangleF(tRect.X + 6, tRect.Bottom - 52, tRect.Width - 12, 42);
                    g.DrawString(lessonQuizActive ? "Clique !" : activeRow.CardBottom[c], fBot, bLight, botBox, sf);
                }
            }

            string toggleLabel = lessonQuizActive ? "RETOURNER EN MODE LECON" : "TESTER CETTE LECON (MINI-JEU) !";
            DrawPillButton(g, rectBtnLessonToggle, toggleLabel, true, lessonQuizActive ? Color.FromArgb(116, 165, 252) : Color.FromArgb(110, 231, 183));
        }

        private void DrawStudyCardsMode(Graphics g, int w, int h) {
            if (currentWord == null) return;
            int cardW = Math.Min(780, w - 100);
            int cardH = Math.Min(420, h - 240);
            Rectangle card = new Rectangle(w / 2 - cardW / 2, h / 2 - cardH / 2 + 20, cardW, cardH);

            DrawRoundedBox(g, card, 32, Color.FromArgb(238, 39, 44, 82), Color.FromArgb(110, 231, 183), 3);

            int iconSz = Math.Min(160, cardH - 80);
            Rectangle iconRect = new Rectangle(card.X + 45, card.Y + (cardH - iconSz) / 2, iconSz, iconSz);
            DrawIllustration(g, currentWord.IconType, iconRect);

            int tx = iconRect.Right + 38;
            int tw = card.Right - tx - 30;
            using (Font fCat = new Font("Segoe UI", 12, FontStyle.Bold))
            using (Font fSrc = new Font("Segoe UI", 24, FontStyle.Bold))
            using (Font fTgt = new Font("Segoe UI", 26, FontStyle.Bold))
            using (SolidBrush bCyan = new SolidBrush(Color.FromArgb(125, 211, 252)))
            using (SolidBrush bWhite = new SolidBrush(Color.FromArgb(248, 250, 252)))
            using (SolidBrush bGreen = new SolidBrush(Color.FromArgb(134, 239, 172))) {
                g.DrawString("CARTE ILLUSTRATION  \u2022  " + currentWord.Category.ToUpper() + " (" + (currentWordIdx + 1) + "/" + activeVocab.Count + ")", fCat, bCyan, tx, card.Y + 32);
                g.DrawString(langNames[srcLangIdx] + " : " + GetWordInline(currentWord, srcLangIdx), fSrc, bWhite, new RectangleF(tx, card.Y + 80, tw, 110));
                g.DrawString(langNames[tgtLangIdx] + " : " + GetWordInline(currentWord, tgtLangIdx), fTgt, bGreen, new RectangleF(tx, card.Y + 205, tw, 130));
            }

            DrawPillButton(g, rectBtnNext, "CARTE SUIVANTE [ESPACE]", true, Color.FromArgb(110, 231, 183));
        }

        private PointF Project3D(float x3d, float y3d, float z3d, float cx, float cy, float fov) {
            float cosY = (float)Math.Cos(mapYaw);
            float sinY = (float)Math.Sin(mapYaw);
            float rx = x3d * cosY - z3d * sinY;
            float rz0 = x3d * sinY + z3d * cosY;

            float cosP = (float)Math.Cos(mapPitch);
            float sinP = (float)Math.Sin(mapPitch);
            float ry = y3d * cosP - rz0 * sinP;
            float rz = y3d * sinP + rz0 * cosP + fov;

            float scale = fov / Math.Max(180f, rz);
            return new PointF(cx + rx * scale, cy + ry * scale);
        }

        private void DrawSimulated3DMapMode(Graphics g, int w, int h) {
            float cx = w * 0.5f;
            float cy = h * 0.56f;
            float fov = 760f;

            int chapNum = GetChapterNumber(currentLevel);
            int chapStartLvl = (chapNum - 1) * 100 + 1;
            int pageStartLvl = chapStartLvl + mapPage * 10;

            using (Font fHead = new Font("Segoe UI", 16, FontStyle.Bold))
            using (Font fSub = new Font("Segoe UI", 11, FontStyle.Regular))
            using (SolidBrush bGold = new SolidBrush(Color.FromArgb(253, 224, 71)))
            using (SolidBrush bGray = new SolidBrush(Color.FromArgb(224, 231, 255))) {
                g.DrawString(string.Format("CARTE 3D SIMULEE  •  CHAPITRE {0} (Niv. {1} à {2})  •  1 NIVEAU = 5 QUESTIONS",
                    chapNum, chapStartLvl, chapStartLvl + 99), fHead, bGold, 30, 124);
                g.DrawString("Glisse la souris sur la carte 3D pour tourner la camera • Clique sur un niveau debloque pour jouer", fSub, bGray, 30, 150);
            }

            float gridSpan = 420f;
            int lines = 8;
            using (Pen gridPen = new Pen(Color.FromArgb(65, 196, 181, 253), 1.5f)) {
                int k;
                for (k = -lines; k <= lines; k++) {
                    float offset = (k / (float)lines) * gridSpan;
                    PointF p1 = Project3D(-gridSpan, 90f, offset, cx, cy, fov);
                    PointF p2 = Project3D(gridSpan, 90f, offset, cx, cy, fov);
                    g.DrawLine(gridPen, p1, p2);

                    PointF p3 = Project3D(offset, 90f, -gridSpan, cx, cy, fov);
                    PointF p4 = Project3D(offset, 90f, gridSpan, cx, cy, fov);
                    g.DrawLine(gridPen, p3, p4);
                }
            }

            PointF[] basePts = new PointF[10];
            PointF[] topPts = new PointF[10];
            float[] radii = new float[10];
            int i;
            for (i = 0; i < 10; i++) {
                float t = i / 9.0f;
                float x3 = (t - 0.5f) * 680f;
                float z3 = (float)Math.Sin(t * Math.PI * 2.2) * 185f;
                float elevation = (i % 2 == 0) ? 24f : 42f;
                if ((pageStartLvl + i) == currentLevel) elevation += 18f;

                basePts[i] = Project3D(x3, 90f, z3, cx, cy, fov);
                topPts[i] = Project3D(x3, 90f - elevation, z3, cx, cy, fov);
                radii[i] = Math.Max(22f, 36f * (fov / Math.Max(250f, fov + z3)));
            }

            using (Pen pathPen = new Pen(Color.FromArgb(200, 125, 211, 252), 5f)) {
                for (i = 0; i < 9; i++) {
                    g.DrawLine(pathPen, topPts[i], topPts[i + 1]);
                }
            }

            for (i = 0; i < 10; i++) {
                int lvlNum = pageStartLvl + i;
                bool unlocked = (lvlNum <= highestLevel);
                bool active = (lvlNum == currentLevel);
                float r = radii[i];
                float bob = active ? (float)Math.Sin(globalTime * 4f) * 6f : 0f;
                PointF pTop = new PointF(topPts[i].X, topPts[i].Y + bob);

                using (Pen pillarPen = new Pen(unlocked ? Color.FromArgb(160, 253, 224, 71) : Color.FromArgb(90, 148, 163, 184), 4f)) {
                    g.DrawLine(pillarPen, basePts[i], pTop);
                }

                using (SolidBrush shad = new SolidBrush(Color.FromArgb(80, 15, 23, 42))) {
                    g.FillEllipse(shad, basePts[i].X - r * 0.75f, basePts[i].Y - r * 0.35f, r * 1.5f, r * 0.7f);
                }

                Color nodeCol = !unlocked ? Color.FromArgb(88, 99, 142) : (active ? Color.FromArgb(253, 224, 71) : Color.FromArgb(110, 231, 183));
                RectangleF nRect = new RectangleF(pTop.X - r, pTop.Y - r, r * 2f, r * 2f);
                rectMapNodes[i] = new Rectangle((int)nRect.X, (int)nRect.Y, (int)nRect.Width, (int)nRect.Height);

                using (LinearGradientBrush nb = new LinearGradientBrush(nRect,
                    ControlPaint.Light(nodeCol, 0.3f), ControlPaint.Dark(nodeCol, 0.15f), 45f)) {
                    g.FillEllipse(nb, nRect);
                }
                using (Pen np = new Pen(active ? Color.White : Color.FromArgb(210, 255, 255, 255), active ? 3.5f : 2f)) {
                    g.DrawEllipse(np, nRect);
                }

                using (Font fLvl = new Font("Segoe UI", 11, FontStyle.Bold))
                using (Font fSubN = new Font("Segoe UI", 8f, FontStyle.Bold))
                using (SolidBrush bTxt = new SolidBrush(unlocked ? Color.FromArgb(24, 28, 58) : Color.White)) {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("N" + lvlNum, fLvl, bTxt, new RectangleF(nRect.X, nRect.Y - 6, nRect.Width, nRect.Height * 0.65f), sf);
                    g.DrawString("5 Q", fSubN, bTxt, new RectangleF(nRect.X, nRect.Y + nRect.Height * 0.45f, nRect.Width, nRect.Height * 0.4f), sf);
                }
            }

            DrawPillButton(g, rectMapPrevPage, "< DIZAINE PRECEDENTE", mapPage > 0, Color.FromArgb(129, 140, 248));
            DrawPillButton(g, rectMapNextPage, "DIZAINE SUIVANTE >", mapPage < 9, Color.FromArgb(129, 140, 248));
        }

        private void DrawIllustration(Graphics g, string type, Rectangle r) {
            DrawRoundedBox(g, r, 24, Color.FromArgb(255, 26, 30, 62), Color.FromArgb(140, 255, 255, 255), 2);
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            float s = r.Width * 0.34f;

            if (type == "sun") {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(253, 224, 71))) g.FillEllipse(b, cx - s * 0.65f, cy - s * 0.65f, s * 1.3f, s * 1.3f);
                using (Pen p = new Pen(Color.FromArgb(252, 196, 112), 4f)) {
                    int k;
                    for (k = 0; k < 8; k++) {
                        double a = k * Math.PI / 4.0 + globalTime;
                        g.DrawLine(p, cx + (float)Math.Cos(a) * s * 0.8f, cy + (float)Math.Sin(a) * s * 0.8f,
                                      cx + (float)Math.Cos(a) * s * 1.15f, cy + (float)Math.Sin(a) * s * 1.15f);
                    }
                }
            } else if (type == "heart") {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(244, 114, 182))) {
                    g.FillEllipse(b, cx - s * 0.85f, cy - s * 0.65f, s * 0.9f, s * 0.9f);
                    g.FillEllipse(b, cx - s * 0.05f, cy - s * 0.65f, s * 0.9f, s * 0.9f);
                    PointF[] tri = new PointF[] { new PointF(cx - s * 0.82f, cy - s * 0.1f), new PointF(cx + s * 0.82f, cy - s * 0.1f), new PointF(cx, cy + s * 0.9f) };
                    g.FillPolygon(b, tri);
                }
            } else if (type == "water") {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(125, 211, 252))) {
                    PointF[] drop = new PointF[] { new PointF(cx, cy - s * 0.95f), new PointF(cx + s * 0.7f, cy + s * 0.2f), new PointF(cx - s * 0.7f, cy + s * 0.2f) };
                    g.FillPolygon(b, drop);
                    g.FillEllipse(b, cx - s * 0.7f, cy - s * 0.35f, s * 1.4f, s * 1.3f);
                }
            } else if (type == "food") {
                using (SolidBrush bowl = new SolidBrush(Color.FromArgb(251, 133, 148)))
                using (SolidBrush broth = new SolidBrush(Color.FromArgb(253, 224, 71)))
                using (Pen chop = new Pen(Color.FromArgb(254, 249, 195), 4f)) {
                    g.FillPie(bowl, cx - s * 0.9f, cy - s * 0.4f, s * 1.8f, s * 1.5f, 0, 180);
                    g.FillEllipse(broth, cx - s * 0.85f, cy + s * 0.15f, s * 1.7f, s * 0.4f);
                    g.DrawLine(chop, cx - s * 0.8f, cy - s * 0.5f, cx + s * 0.9f, cy - s * 0.2f);
                    g.DrawLine(chop, cx - s * 0.8f, cy - s * 0.25f, cx + s * 0.9f, cy - s * 0.05f);
                }
            } else if (type == "check") {
                using (Pen p = new Pen(Color.FromArgb(110, 231, 183), 8f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
                    g.DrawLine(p, cx - s * 0.7f, cy, cx - s * 0.15f, cy + s * 0.6f);
                    g.DrawLine(p, cx - s * 0.15f, cy + s * 0.6f, cx + s * 0.8f, cy - s * 0.6f);
                }
            } else if (type == "cross") {
                using (Pen p = new Pen(Color.FromArgb(251, 113, 133), 8f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
                    g.DrawLine(p, cx - s * 0.65f, cy - s * 0.65f, cx + s * 0.65f, cy + s * 0.65f);
                    g.DrawLine(p, cx + s * 0.65f, cy - s * 0.65f, cx - s * 0.65f, cy + s * 0.65f);
                }
            } else if (type == "compass") {
                using (Pen ring = new Pen(Color.FromArgb(147, 197, 253), 4f))
                using (SolidBrush needle = new SolidBrush(Color.FromArgb(244, 114, 182))) {
                    g.DrawEllipse(ring, cx - s * 0.85f, cy - s * 0.85f, s * 1.7f, s * 1.7f);
                    PointF[] ptr = new PointF[] { new PointF(cx, cy - s * 0.75f), new PointF(cx + s * 0.25f, cy), new PointF(cx, cy + s * 0.75f), new PointF(cx - s * 0.25f, cy) };
                    g.FillPolygon(needle, ptr);
                }
            } else if (type == "coin") {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(253, 224, 71)))
                using (Pen p = new Pen(Color.FromArgb(217, 119, 6), 3f)) {
                    g.FillEllipse(b, cx - s * 0.8f, cy - s * 0.8f, s * 1.6f, s * 1.6f);
                    g.DrawEllipse(p, cx - s * 0.8f, cy - s * 0.8f, s * 1.6f, s * 1.6f);
                    g.DrawRectangle(p, cx - s * 0.22f, cy - s * 0.22f, s * 0.44f, s * 0.44f);
                }
            } else if (type == "train") {
                using (SolidBrush body = new SolidBrush(Color.FromArgb(241, 245, 249)))
                using (SolidBrush stripe = new SolidBrush(Color.FromArgb(116, 165, 252))) {
                    g.FillRectangle(body, cx - s * 0.7f, cy - s * 0.7f, s * 1.4f, s * 1.2f);
                    g.FillRectangle(stripe, cx - s * 0.7f, cy + s * 0.05f, s * 1.4f, s * 0.22f);
                    g.FillEllipse(Brushes.Gold, cx - s * 0.5f, cy + s * 0.32f, s * 0.22f, s * 0.22f);
                    g.FillEllipse(Brushes.Gold, cx + s * 0.28f, cy + s * 0.32f, s * 0.22f, s * 0.22f);
                }
            } else {
                using (SolidBrush b = new SolidBrush(langColors[tgtLangIdx])) {
                    g.FillEllipse(b, cx - s * 0.75f, cy - s * 0.75f, s * 1.5f, s * 1.5f);
                }
                using (Font f = new Font("Segoe UI", 22, FontStyle.Bold)) {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(langCodes[tgtLangIdx], f, Brushes.White, new RectangleF(r.X, r.Y, r.Width, r.Height), sf);
                }
            }
        }

        private void DrawPillButton(Graphics g, Rectangle rect, string text, bool active, Color accent) {
            bool hover = rect.Contains(mousePos);
            Color fill = active ? accent : (hover ? Color.FromArgb(67, 75, 128) : Color.FromArgb(215, 39, 44, 82));
            int rad = Math.Min(20, Math.Max(12, rect.Height / 2));
            DrawRoundedBox(g, rect, rad, fill, active ? Color.White : accent, active ? 2 : 1.5f);
            Color txtCol = active ? Color.FromArgb(24, 28, 58) : Color.FromArgb(248, 250, 252);
            using (Font f = new Font("Segoe UI", 8.8f, FontStyle.Bold))
            using (SolidBrush b = new SolidBrush(txtCol)) {
                StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(text, f, b, rect, sf);
            }
        }

        private void DrawRoundedBox(Graphics g, Rectangle rect, int radius, Color fill, Color border, float borderWidth) {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            int d = radius * 2;
            using (GraphicsPath path = new GraphicsPath()) {
                path.AddArc(rect.X, rect.Y, d, d, 180, 90);
                path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
                path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
                path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
                path.CloseFigure();

                using (SolidBrush sb = new SolidBrush(fill)) g.FillPath(sb, path);
                if (borderWidth > 0 && border != Color.Transparent) {
                    using (Pen p = new Pen(border, borderWidth)) g.DrawPath(p, path);
                }
            }
        }

        [STAThread]
        static void Main() {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
