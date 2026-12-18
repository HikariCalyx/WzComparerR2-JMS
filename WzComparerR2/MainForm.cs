using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Linq;
using System.Reflection;
using System.IO;
using System.Xml;
using Timer = System.Timers.Timer;
using System.Threading;
using System.Threading.Tasks;
using DevComponents.DotNetBar;
using DevComponents.DotNetBar.Controls;
using DevComponents.AdvTree;
using DevComponents.AdvTree.Display;
using WzComparerR2.WzLib;
using WzComparerR2.UnityLib.Classic;
using WzComparerR2.UnityLib.Unity;
using WzComparerR2.UnityLib.Wzjs;
using WzComparerR2.Common;
using WzComparerR2.CharaSimControl;
using WzComparerR2.PluginBase;
using WzComparerR2.CharaSim;
using WzComparerR2.Comparer;
using WzComparerR2.Controls;
using WzComparerR2.Rendering;
using WzComparerR2.Config;
using WzComparerR2.Animation;
using WzComparerR2.Encoders;
using static Microsoft.Xna.Framework.MathHelper;
using Microsoft.Win32;
using SharpDX;
using System.Drawing.Imaging;
using Newtonsoft.Json.Linq;

namespace WzComparerR2
{
    public partial class MainForm : Office2007RibbonForm, PluginContextProvider
    {
        public MainForm()
        {
            InitializeComponent();
            this.FormClosing += new FormClosingEventHandler(MainForm_FormClosing);
            this.Shown += new EventHandler(MainForm_Shown);
#if NET6_0_OR_GREATER
            // https://learn.microsoft.com/en-us/dotnet/core/compatibility/fx-core#controldefaultfont-changed-to-segoe-ui-9pt
            this.Font = new Font(new FontFamily("MS Gothic"), 9f);
#endif
            Form.CheckForIllegalCrossThreadCalls = false;
            this.MinimumSize = new Size(600, 450);
            advTree1.AfterNodeSelect += new AdvTreeNodeEventHandler(advTree1_AfterNodeSelect_2);
            advTree2.AfterNodeSelect += new AdvTreeNodeEventHandler(advTree2_AfterNodeSelect_2);
            //new ImageDragHandler(this.pictureBox1).AttachEvents();
            RegisterPluginEvents();
            createStyleItems();
            initFields();
            loadUIState();
        }

        public List<Wz_Structure> openedWz;
        private Dictionary<Node, UnityAssetDocument> openedUnitySources;

        /// <summary>最近使った項目で Unity アセットフォルダーを表す接頭辞です。</summary>
        private const string UnityRecentPrefix = "unity:";

        /// <summary>開啟中的 Unity 資產資料集；保留根 Wz_Node 以免 AdvTree 的 WeakReference 失效。</summary>
        private sealed class UnityAssetDocument
        {
            public UnityAssetDocument(ClassicWzSource source, Wz_Node rootNode, string sourcePath)
            {
                this.Source = source;
                this.RootNode = rootNode;
                this.SourcePath = sourcePath;
            }

            public ClassicWzSource Source { get; }
            public Wz_Node RootNode { get; }

            /// <summary>ユーザーが選択したフォルダー（bundle フォルダーとは限りません）。</summary>
            public string SourcePath { get; }

            /// <summary>advTree1 内で <see cref="RootNode"/> に対応するノード。</summary>
            public Node TreeNode { get; set; }

            /// <summary>String/Etc/Quest 資產整理成的類 WZ 節點，供 StringLinker 使用。</summary>
            public ClassicStringLinkerTables StringTables { get; set; }
        }
        StringLinker stringLinker;
        HistoryList<Node> historyNodeList;
        bool historySelecting;

        //soundPlayer
        BassSoundPlayer soundPlayer;
        Timer soundTimer;
        bool timerChangeValue;

        //charaSim
        AfrmTooltip tooltipQuickView;
        CharaSimControlGroup charaSimCtrl;
        AdvTree lastSelectedTree;
        DefaultLevel skillDefaultLevel = DefaultLevel.Level0;
        int skillInterval = 32;

        /// <summary>前回 Unity データセットを開いたときに選択した地域コード。多地域のデータセットを再度開くときの既定値として使用します。</summary>
        string lastUnityLocale;

        //compare
        Thread compareThread;

        private void initFields()
        {
            openedWz = new List<Wz_Structure>();
            openedUnitySources = new Dictionary<Node, UnityAssetDocument>();
            stringLinker = new StringLinker();
            historyNodeList = new HistoryList<Node>();

            /*
            tooltipQuickView = new AfrmTooltip();
            tooltipQuickView = new AfrmTooltip();
            tooltipQuickView.Visible = false;
            tooltipQuickView.StringLinker = this.stringLinker;
            tooltipQuickView.KeyDown += new KeyEventHandler(afrm_KeyDown);
            tooltipQuickView.ShowID = true;
            tooltipQuickView.ShowMenu = true;
            */

            charaSimCtrl = new CharaSimControlGroup();
            charaSimCtrl.StringLinker = this.stringLinker;
            charaSimCtrl.Character = new Character();
            charaSimCtrl.Character.Name = "光卡的拉羊羊";
            charaSimCtrl.UIItem.Visible = false;
            charaSimCtrl.UIItem.VisibleChanged += new EventHandler(afrm_VisibleChanged);
            charaSimCtrl.UIStat.Visible = false;
            charaSimCtrl.UIStat.VisibleChanged += new EventHandler(afrm_VisibleChanged);
            charaSimCtrl.UIEquip.Visible = false;
            charaSimCtrl.UIEquip.VisibleChanged += new EventHandler(afrm_VisibleChanged);

            tooltipQuickView = charaSimCtrl.TooltipQuickView;
            tooltipQuickView.Visible = false;
            tooltipQuickView.StringLinker = this.stringLinker;
            tooltipQuickView.KeyDown += new KeyEventHandler(afrm_KeyDown);
            tooltipQuickView.ShowID = true;
            tooltipQuickView.ShowMenu = true;
            tooltipQuickView.OnStatusUpdate = (status) =>
            {
                labelItemStatus.Text = status;
            };

            string[] images = new string[] { "dir", "mp3", "num", "png", "str", "uol", "vector", "img", "rawdata", "convex", "video" };
            foreach (string img in images)
            {
                imageList1.Images.Add(img, (Image)Properties.Resources.ResourceManager.GetObject(img));
            }

            soundPlayer = new BassSoundPlayer();
            if (!soundPlayer.Init())
            {
                ManagedBass.Errors error = soundPlayer.GetLastError();
                MessageBoxEx.Show("Failed to initialize Bass\r\n\r\nError: " + (int)error + "(" + error + ")", LocalizedString_JP.COMMON_ERROR);
            }
            soundTimer = new Timer(120d);
            soundTimer.Elapsed += new System.Timers.ElapsedEventHandler(soundTimer_Elapsed);
            soundTimer.Enabled = true;

            PluginBase.PluginManager.WzFileFinding += new FindWzEventHandler(CharaSimLoader_WzFileFinding);
            CharaSimLoader.ActionDelayResolver = this.ResolveUnityActionDelay;
            QuestTooltipRenderer.ExternalNodeResolver = this.FindUnityNodeByPath;
            Wz_NodeExtension.ExternalTypeResolver = this.ResolveUnityWzType;
            Wz_NodeExtension.ExternalImageResolver = this.ResolveUnityImageNode;

            foreach (WzPngComparison comp in Enum.GetValues(typeof(WzPngComparison)))
            {
                cmbComparePng.Items.Add(comp);
            }
            cmbComparePng.SelectedItem = WzPngComparison.SizeAndDataLength;

            foreach (var i in Enum.GetValues(typeof(Wz_Type)))
            {
                if (i is Wz_Type wzType && wzType != Wz_Type.Unknown)
                {
                    this.clbRootNode.Items.Add(wzType.ToString(), true);
                }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            saveUIState();
        }

        private void saveUIState()
        {
            UIStateConfig.Default.WindowState = (int)this.WindowState;
            UIStateConfig.Default.WindowWidth = this.Size.Width;
            UIStateConfig.Default.WindowHeight = this.Size.Height;
            UIStateConfig.Default.RibbonExpanded = this.ribbonControl1.Expanded;
            UIStateConfig.Default.SelectedRibbonTabIndex = this.ribbonControl1.SelectedRibbonTabItem.Name.Last() - '0';
            UIStateConfig.Default.SplitterPosition1 = this.expandableSplitter1.SplitPosition;
            UIStateConfig.Default.SplitterPosition2 = this.expandableSplitter2.SplitPosition;
            UIStateConfig.Default.ColumnWidth3 = this.columnHeader3.Width.Absolute;
            UIStateConfig.Default.ColumnWidth4 = this.columnHeader4.Width.Absolute;
            UIStateConfig.Default.ColumnWidth5 = this.columnHeader5.Width.Absolute;
            UIStateConfig.Default.ColumnWidth6 = this.columnHeader6.Width;
            UIStateConfig.Default.ColumnWidth7 = this.columnHeader7.Width;
            UIStateConfig.Default.ColumnWidth8 = this.columnHeader8.Width;
            UIStateConfig.Default.ColumnWidth9 = this.columnHeader9.Width;
            UIStateConfig.Default.BarLayout = this.dotNetBarManager1.LayoutDefinition;
            ConfigManager.Save();
        }

        private void loadUIState()
        {
            try
            {
                this.WindowState = (FormWindowState)UIStateConfig.Default.WindowState.Value;
                this.Size = new Size(UIStateConfig.Default.WindowWidth, UIStateConfig.Default.WindowHeight);
                if (this.ribbonControl1.Expanded = UIStateConfig.Default.RibbonExpanded)
                {
                    switch (UIStateConfig.Default.SelectedRibbonTabIndex)
                    {
                        case 1: this.ribbonControl1.SelectedRibbonTabItem = this.ribbonTabItem1; break;
                        case 2: this.ribbonControl1.SelectedRibbonTabItem = this.ribbonTabItem2; break;
                        case 3: this.ribbonControl1.SelectedRibbonTabItem = this.ribbonTabItem3; break;
                        default: this.ribbonControl1.SelectFirstVisibleRibbonTab(); break;
                    }
                }
                this.expandableSplitter1.SplitPosition = UIStateConfig.Default.SplitterPosition1;
                this.expandableSplitter2.SplitPosition = UIStateConfig.Default.SplitterPosition2;
                this.columnHeader3.Width.Absolute = UIStateConfig.Default.ColumnWidth3;
                this.columnHeader4.Width.Absolute = UIStateConfig.Default.ColumnWidth4;
                this.columnHeader5.Width.Absolute = UIStateConfig.Default.ColumnWidth5;
                this.columnHeader6.Width = UIStateConfig.Default.ColumnWidth6;
                this.columnHeader7.Width = UIStateConfig.Default.ColumnWidth7;
                this.columnHeader8.Width = UIStateConfig.Default.ColumnWidth8;
                this.columnHeader9.Width = UIStateConfig.Default.ColumnWidth9;
                this.dotNetBarManager1.LayoutDefinition = UIStateConfig.Default.BarLayout;
            }
            catch (Exception ex)
            {
                this.WindowState = FormWindowState.Normal;
                this.Size = new Size(1200, 800); // = new Size(766, 520);
                this.ribbonControl1.Expanded = false; // = false;
                this.expandableSplitter1.SplitPosition = 468; // = 233;
                this.expandableSplitter2.SplitPosition = 230; // = 255;
                this.columnHeader3.Width.Absolute = 150;
                this.columnHeader4.Width.Absolute = 150;
                this.columnHeader5.Width.Absolute = 150;
                this.columnHeader6.Width = 80;
                this.columnHeader7.Width = 200; // = 100
                this.columnHeader8.Width = 600; // = 350
                this.columnHeader9.Width = 250; // = 150
                this.dotNetBarManager1.LayoutDefinition = "<dotnetbarlayout version=\"6\" zorder=\"7,8,1,0\"><docksite size=\"0\" dockingside=\"Top\" originaldocksitesize=\"0\" /><docksite size=\"182\" dockingside=\"Bottom\" originaldocksitesize=\"0\"><dockcontainer orientation=\"1\" w=\"0\" h=\"0\"><barcontainer w=\"1184\" h=\"179\"><bar name=\"bar1\" dockline=\"0\" layout=\"2\" dockoffset=\"0\" state=\"2\" dockside=\"4\" visible=\"true\"><items><item name=\"dockContainerItem1\" origBar=\"\" origPos=\"-1\" pos=\"0\" /></items></bar></barcontainer></dockcontainer></docksite><docksite size=\"0\" dockingside=\"Left\" originaldocksitesize=\"0\" /><docksite size=\"0\" dockingside=\"Right\" originaldocksitesize=\"0\" /><bars /></dotnetbarlayout>";
            }
        }

        /// <summary>
        /// 插件加载时执行的方法，用于初始化配置文件。
        /// </summary>
        internal async void PluginOnLoad()
        {
            ConfigManager.RegisterAllSection(this.GetType().Assembly);
            var conf = ImageHandlerConfig.Default;
            //刷新最近打开文件列表
            refreshRecentDocItems();
            //读取CharaSim配置
            UpdateCharaSimSettings();
            //wz加载配置
            UpdateWzLoadingSettings();
            //Translator Configuration Load
            UpdateTranslateSettings();
            //Discord Config
            UpdateDiscordConfig();

            //杂项配置
            labelItemAutoSaveFolder.Text = ImageHandlerConfig.Default.AutoSavePictureFolder;
            buttonItemAutoSave.Checked = ImageHandlerConfig.Default.AutoSaveEnabled;
            comboBoxItemLanguage.SelectedIndex = Clamp(CharaSimConfig.Default.SelectedFontIndex, 0, comboBoxItemLanguage.Items.Count);
            buttonItemIgnoreArticles.Checked = WcR2Config.Default.IgnoreArticles;

            //更新界面颜色
            styleManager1.ManagerStyle = WcR2Config.Default.MainStyle;
            UpdateButtonItemStyles();
            styleManager1.ManagerColorTint = WcR2Config.Default.MainStyleColor;
        }

        void UpdateCharaSimSettings()
        {
            var Setting = CharaSimConfig.Default;
            this.buttonItemAutoQuickView.Checked = Setting.AutoQuickView;
            tooltipQuickView.PreferredStringCopyMethod = Setting.PreferredStringCopyMethod;
            tooltipQuickView.CopyParsedSkillString = Setting.CopyParsedSkillString;
            tooltipQuickView.Enable22AniStyle = Setting.Enable22AniStyle;
            tooltipQuickView.SkillRender.ShowProperties = Setting.Skill.ShowProperties;
            tooltipQuickView.SkillRender.ShowObjectID = Setting.Skill.ShowID;
            tooltipQuickView.SkillRender.ShowDelay = Setting.Skill.ShowDelay;
            tooltipQuickView.SkillRender.DisplayCooltimeMSAsSec = Setting.Skill.DisplayCooltimeMSAsSec;
            tooltipQuickView.SkillRender.DisplayPermyriadAsPercent = Setting.Skill.DisplayPermyriadAsPercent;
            tooltipQuickView.SkillRender.IgnoreEvalError = Setting.Skill.IgnoreEvalError;
            tooltipQuickView.SkillRender.ShowRangeCoordinates = Setting.Skill.ShowRangeCoordinates;
            tooltipQuickView.SkillRender.Enable22AniStyle = Setting.Enable22AniStyle;
            this.skillDefaultLevel = Setting.Skill.DefaultLevel;
            this.skillInterval = Setting.Skill.IntervalLevel;
            tooltipQuickView.GearRender.ShowObjectID = Setting.Gear.ShowID;
            tooltipQuickView.GearRender.ShowSpeed = Setting.Gear.ShowWeaponSpeed;
            tooltipQuickView.GearRender.ShowLevelOrSealed = Setting.Gear.ShowLevelOrSealed;
            tooltipQuickView.GearRender.ShowMedalTag = Setting.Gear.ShowMedalTag;
            tooltipQuickView.GearRender.ShowSoldPrice = Setting.Gear.ShowSoldPrice;
            tooltipQuickView.GearRender.ShowCashPurchasePrice = Setting.Gear.ShowCashPurchasePrice;
            tooltipQuickView.GearRender.ShowCombatPower = Setting.Gear.ShowCombatPower;
            tooltipQuickView.GearRender.AutoTitleWrap = Setting.Gear.AutoTitleWrap;
            tooltipQuickView.GearRender.CosmeticHairColor = Setting.Item.CosmeticHairColor;
            tooltipQuickView.GearRender.CosmeticFaceColor = Setting.Item.CosmeticFaceColor;
            tooltipQuickView.GearRender.ShowApplicablePet = Setting.Misc.LocatePetEquip;
            tooltipQuickView.GearRenderLegacy.ShowObjectID = Setting.Gear.ShowID;
            tooltipQuickView.GearRenderLegacy.ShowSoldPrice = Setting.Gear.ShowSoldPrice;
            tooltipQuickView.GearRenderLegacy.ShowCashPurchasePrice = Setting.Gear.ShowCashPurchasePrice;
            tooltipQuickView.GearRenderLegacy.ShowMedalTag = Setting.Gear.ShowMedalTag;
            tooltipQuickView.GearRender3.ShowObjectID = Setting.Gear.ShowID;
            tooltipQuickView.GearRender3.ShowSpeed = Setting.Gear.ShowWeaponSpeed;
            tooltipQuickView.GearRender3.ShowLevelOrSealed = Setting.Gear.ShowLevelOrSealed;
            tooltipQuickView.GearRender3.ShowSoldPrice = Setting.Gear.ShowSoldPrice;
            tooltipQuickView.GearRender3.ShowCashPurchasePrice = Setting.Gear.ShowCashPurchasePrice;
            tooltipQuickView.GearRender3.AutoTitleWrap = Setting.Gear.AutoTitleWrap;
            tooltipQuickView.GearRender3.CosmeticHairColor = Setting.Item.CosmeticHairColor;
            tooltipQuickView.GearRender3.CosmeticFaceColor = Setting.Item.CosmeticFaceColor;
            tooltipQuickView.GearRender3.ShowApplicablePet = Setting.Misc.LocatePetEquip;
            tooltipQuickView.ItemRender.ShowObjectID = Setting.Item.ShowID;
            tooltipQuickView.ItemRender.LinkRecipeInfo = Setting.Item.LinkRecipeInfo;
            tooltipQuickView.ItemRender.LinkRecipeItem = Setting.Item.LinkRecipeItem;
            tooltipQuickView.ItemRender.ShowLevelOrSealed = Setting.Gear.ShowLevelOrSealed;
            tooltipQuickView.ItemRender.ShowNickTag = Setting.Item.ShowNickTag;
            tooltipQuickView.ItemRender.ShowSoldPrice = Setting.Item.ShowSoldPrice;
            tooltipQuickView.ItemRender.ShowCashPurchasePrice = Setting.Item.ShowCashPurchasePrice;
            tooltipQuickView.ItemRender.ShowLinkedTamingMob = Setting.Item.ShowLinkedTamingMob;
            tooltipQuickView.ItemRender.CosmeticHairColor = Setting.Item.CosmeticHairColor;
            tooltipQuickView.ItemRender.CosmeticFaceColor = Setting.Item.CosmeticFaceColor;
            tooltipQuickView.ItemRender.Enable22AniStyle = Setting.Enable22AniStyle;
            tooltipQuickView.ItemRender.ShowDamageSkin = Setting.DamageSkin.ShowDamageSkin;
            tooltipQuickView.ItemRender.ShowDamageSkinID = Setting.DamageSkin.ShowDamageSkinID;
            tooltipQuickView.ItemRender.UseMiniSizeDamageSkin = Setting.DamageSkin.UseMiniSize;
            tooltipQuickView.ItemRender.AlwaysUseMseaFormatDamageSkin = Setting.DamageSkin.AlwaysUseMseaFormat;
            tooltipQuickView.ItemRender.DisplayUnitOnSingleLine = Setting.DamageSkin.DisplayUnitOnSingleLine;
            tooltipQuickView.ItemRender.UseInGameSpacing = Setting.DamageSkin.UseInGameSpacing;
            tooltipQuickView.ItemRender.DamageSkinNumber = Setting.DamageSkin.DamageSkinNumber;
            tooltipQuickView.ItemRender.AllowFamiliarOutOfBounds = Setting.Familiar.AllowOutOfBounds;
            tooltipQuickView.ItemRender.UseCTFamiliarRender = Setting.Familiar.UseCTFamiliarUI;
            tooltipQuickView.ItemRender.ShowApplicablePetEquip = Setting.Misc.LocatePetEquip;
            tooltipQuickView.ItemRender3.ShowObjectID = Setting.Item.ShowID;
            tooltipQuickView.ItemRender3.LinkRecipeInfo = Setting.Item.LinkRecipeInfo;
            tooltipQuickView.ItemRender3.LinkRecipeItem = Setting.Item.LinkRecipeItem;
            tooltipQuickView.ItemRender3.ShowLevelOrSealed = Setting.Gear.ShowLevelOrSealed;
            tooltipQuickView.ItemRender3.ShowNickTag = Setting.Item.ShowNickTag;
            tooltipQuickView.ItemRender3.ShowSoldPrice = Setting.Item.ShowSoldPrice;
            tooltipQuickView.ItemRender3.ShowCashPurchasePrice = Setting.Item.ShowCashPurchasePrice;
            tooltipQuickView.ItemRender3.ShowLinkedTamingMob = Setting.Item.ShowLinkedTamingMob;
            tooltipQuickView.ItemRender3.ShowApplicablePetEquip = Setting.Misc.LocatePetEquip;
            tooltipQuickView.ItemRender3.CosmeticHairColor = Setting.Item.CosmeticHairColor;
            tooltipQuickView.ItemRender3.CosmeticFaceColor = Setting.Item.CosmeticFaceColor;
            tooltipQuickView.ItemRender3.ShowDamageSkin = Setting.DamageSkin.ShowDamageSkin;
            tooltipQuickView.ItemRender3.ShowDamageSkinID = Setting.DamageSkin.ShowDamageSkinID;
            tooltipQuickView.ItemRender3.UseMiniSizeDamageSkin = Setting.DamageSkin.UseMiniSize;
            tooltipQuickView.ItemRender3.AlwaysUseMseaFormatDamageSkin = Setting.DamageSkin.AlwaysUseMseaFormat;
            tooltipQuickView.ItemRender3.DisplayUnitOnSingleLine = Setting.DamageSkin.DisplayUnitOnSingleLine;
            tooltipQuickView.ItemRender3.UseInGameSpacing = Setting.DamageSkin.UseInGameSpacing;
            tooltipQuickView.ItemRender3.DamageSkinNumber = Setting.DamageSkin.DamageSkinNumber;
            tooltipQuickView.ItemRender3.AllowFamiliarOutOfBounds = Setting.Familiar.AllowOutOfBounds;
            tooltipQuickView.ItemRender3.UseCTFamiliarRender = Setting.Familiar.UseCTFamiliarUI;
            tooltipQuickView.UseCTFamiliarUI = Setting.Familiar.UseCTFamiliarUI;
            tooltipQuickView.FamiliarRender.AllowOutOfBounds = Setting.Familiar.AllowOutOfBounds;
            tooltipQuickView.FamiliarRender2.AllowOutOfBounds = Setting.Familiar.AllowOutOfBounds;
            tooltipQuickView.EnableAssembleTooltip = Setting.Item.UseAssembleUI;
            tooltipQuickView.EnableLegacyUnityUI = Setting.Misc.EnableLegacyUnityUI;
            tooltipQuickView.MapRender.ShowMiniMap = Setting.Map.ShowMiniMap;
            tooltipQuickView.MapRender.ShowObjectID = Setting.Map.ShowMapObjectID;
            tooltipQuickView.MapRender.ShowMobNpcObjectID = Setting.Map.ShowMobNpcObjectID;
            tooltipQuickView.MapRender.ShowBgmName = Setting.Map.ShowBgmName;
            tooltipQuickView.MapRender.Enable22AniStyle = Setting.Enable22AniStyle;
            tooltipQuickView.MapRender.ShowMiniMapMob = Setting.Map.ShowMiniMapMob;
            tooltipQuickView.MapRender.ShowMiniMapNpc = Setting.Map.ShowMiniMapNpc;
            tooltipQuickView.MapRender.ShowMiniMapPortal = Setting.Map.ShowMiniMapPortal;
            tooltipQuickView.MobRender.MaxWidth = Screen.PrimaryScreen.Bounds.Width;
            tooltipQuickView.MobRender.ShowAllSubMobAtOnce = Setting.Mob.ShowAllSubMobAtOnce;
            tooltipQuickView.MobRender.EnableWorldArchive = Setting.Misc.EnableWorldArchive;
            tooltipQuickView.MobRender.EnableMonsterBook = Setting.Mob.EnableMonsterBook;
            tooltipQuickView.NpcRender.ShowAllIllustAtOnce = Setting.Npc.ShowAllIllustAtOnce;
            tooltipQuickView.NpcRender.ShowNpcQuotes = Setting.Npc.ShowNpcQuotes;
            tooltipQuickView.NpcRender.EnableWorldArchive = Setting.Misc.EnableWorldArchive;
            tooltipQuickView.QuestRender.ShowObjectID = Setting.Quest.ShowID;
            tooltipQuickView.QuestRender.DefaultState = Setting.Quest.DefaultState;
            tooltipQuickView.QuestRender.ShowAllStates = Setting.Quest.ShowAllStates;

            tooltipQuickView.RecipeRender.ShowObjectID = Setting.Recipe.ShowID;
            tooltipQuickView.RecipeRender.Enable22AniStyle = Setting.Enable22AniStyle;
            GearGraphics.is22aniStyle = Setting.Enable22AniStyle;
            charaSimCtrl.Enable22AniStyle = Setting.Enable22AniStyle;
        }

        void UpdateWzLoadingSettings()
        {
            var config = WcR2Config.Default;
            Encoding enc;
            try
            {
                enc = Encoding.GetEncoding(config.WzEncoding);
            }
            catch
            {
                enc = null;
            }
            Wz_Structure.DefaultEncoding = enc;
            Wz_Structure.DefaultAutoDetectExtFiles = config.AutoDetectExtFiles;
            Wz_Structure.DefaultImgCheckDisabled = config.ImgCheckDisabled;
            switch (config.PreferredClientRegion)
            {
                default:
                case 0:
                    this.buttonItemJMS.Checked = true;
                    break;
                case 1:
                    this.buttonItemKMS.Checked = true;
                    break;
                case 2:
                    this.buttonItemKMST.Checked = true;
                    break;
                case 3:
                    this.buttonItemMSN.Checked = true;
                    break;
                case 4:
                    this.buttonItemGMS.Checked = true;
                    break;
                case 5:
                    this.buttonItemGMSC.Checked = true;
                    break;
                case 6:
                    this.buttonItemGMSC.Checked = true;
                    break;
                case 7:
                    this.buttonItemGMSPTS.Checked = true;
                    break;
                case 8:
                    this.buttonItemCMS.Checked = true;
                    break;
            }
        }

        void UpdateTranslateSettings()
        {
            var config = WcR2Config.Default;
            Translator.DefaultDesiredLanguage = config.DesiredLanguage;
            Translator.DefaultMozhiBackend = config.MozhiBackend;
            Translator.DefaultLanguageModel = config.LanguageModel;
            Translator.OAITranslateBaseURL = config.OpenAIBackend;
            Translator.DefaultOpenAISystemMessage = config.OpenAISystemMessage;
            Translator.DefaultPreferredTranslateEngine = config.PreferredTranslateEngine;
            Translator.DefaultTranslateAPIKey = config.NxSecretKey;
            Translator.DefaultPreferredLayout = config.PreferredLayout;
            Translator.IsTranslateEnabled = (config.PreferredLayout > 0);
            Translator.DefaultDetectCurrency = config.DetectCurrency;
            Translator.DefaultDesiredCurrency = config.DesiredCurrency;
            Translator.DefaultLMTemperature = config.LMTemperature;
            Translator.DefaultMaximumToken = config.MaximumToken;
            Translator.IsExtraParamEnabled = config.OpenAIExtraOption;
            Translator.ExchangeTable = null;
            Translator.InitializeCache();
        }

        void UpdateDiscordConfig()
        {
            var config = WcR2Config.Default;
            DiscordService.BotToken = config.DiscordBotToken;
            DiscordService.ChannelIDList = config.DiscordChannelID;
        }

        async Task AutomaticCheckUpdate()
        {
            var config = WcR2Config.Default;
            if (config.EnableAutoUpdate)
            {
                var updater = new Updater();
                try
                {
                    await updater.QueryUpdateAsync();
                    if (updater.UpdateAvailable)
                    {
                        ToastNotification.Show(this, $"更新が検出されました: {updater.LatestVersionString}", 5000, eToastPosition.TopCenter);
                        var frmUpdater = new FrmUpdater(updater, styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark);
                        frmUpdater.LoadConfig(config);
                        frmUpdater.ShowDialog(this);
                    }
                }
                catch
                {
                    // ignore error
                }
            }
        }

        void CharaSimLoader_WzFileFinding(object sender, FindWzEventArgs e)
        {
            string[] fullPath = null;
            if (!string.IsNullOrEmpty(e.FullPath)) //用fullpath作为输入参数
            {
                fullPath = e.FullPath.Split('/', '\\');
                e.WzType = Enum.TryParse<Wz_Type>(fullPath[0], true, out var wzType) ? wzType : Wz_Type.Unknown;
            }

            List<Wz_Node> preSearch = new List<Wz_Node>();
            if (e.WzType != Wz_Type.Unknown) //用wztype作为输入参数
            {
                IEnumerable<Wz_Structure> preSearchWz = e.WzFile?.WzStructure != null ?
                    Enumerable.Repeat(e.WzFile.WzStructure, 1) :
                    this.openedWz;
                foreach (var wzs in preSearchWz)
                {
                    Wz_File baseWz = null;
                    bool find = false;
                    foreach (Wz_File wz_f in wzs.wz_files)
                    {
                        if (wz_f.Type == e.WzType)
                        {
                            if (wz_f.Node.Nodes.Count <= 0)
                            {
                                continue;
                            }
                            preSearch.Add(wz_f.Node);
                            find = true;
                            //e.WzFile = wz_f;
                        }
                        if (wz_f.Type == Wz_Type.Base)
                        {
                            baseWz = wz_f;
                        }
                    }

                    // detect data.wz
                    if (baseWz != null && !find)
                    {
                        string key = e.WzType.ToString();
                        foreach (Wz_Node node in baseWz.Node.Nodes)
                        {
                            if (node.Text == key && node.Nodes.Count > 0)
                            {
                                preSearch.Add(node);
                            }
                        }
                    }
                }
            }

            if (fullPath == null || fullPath.Length <= 1)
            {
                if (e.WzType != Wz_Type.Unknown) //wzFile を返す
                {
                    if (preSearch.Count > 0)
                    {
                        e.WzNode = preSearch[0];
                        e.WzFile = preSearch[0].Value as Wz_File;
                    }
                    else
                    {
                        e.WzNode = this.FindUnityTypeNode(e.WzType);
                    }
                }
                return;
            }

            foreach (var wzFileNode in preSearch)
            {
                var searchNode = wzFileNode;
                for (int i = 1; i < fullPath.Length && searchNode != null; i++)
                {
                    searchNode = searchNode.Nodes[fullPath[i]];
                    var img = searchNode.GetValueEx<Wz_Image>(null);
                    if (img != null)
                    {
                        searchNode = img.TryExtract() ? img.Node : null;
                    }
                }

                if (searchNode != null)
                {
                    e.WzNode = searchNode;
                    e.WzFile = wzFileNode.Value as Wz_File;
                    return;
                }
            }
            // 検索失敗: Unity データセットを検索します（.img 拡張子なし、ディレクトリ構成も異なる）
            e.WzNode = this.FindUnityNodeByPath(e.FullPath);
        }

        /// <summary>Unity データセット内で <paramref name="wzType"/> に対応するルートノード（Base はデータセット全体）。</summary>
        private Wz_Node FindUnityTypeNode(Wz_Type wzType)
        {
            if (this.openedUnitySources == null || this.openedUnitySources.Count == 0)
            {
                return null;
            }
            foreach (UnityAssetDocument document in this.openedUnitySources.Values)
            {
                Wz_Node root = document.RootNode;
                if (wzType == Wz_Type.Base)
                {
                    // Unity データセットには Base.wz がありません。開いていれば利用可能とみなします。
                    return root;
                }
                foreach (Wz_Node child in root.Nodes)
                {
                    if (string.Equals(child.Text, wzType.ToString(), StringComparison.OrdinalIgnoreCase))
                    {
                        return child;
                    }
                }
            }
            return null;
        }

        #region 界面主题配置
        private void createStyleItems()
        {
            //添加菜单
            foreach (eStyle style in Enum.GetValues(typeof(eStyle)).OfType<eStyle>().Distinct())
            {
                var buttonItemStyle = new ButtonItem() { Tag = style, Text = style.ToString(), Checked = (styleManager1.ManagerStyle == style) };
                buttonItemStyle.Click += new EventHandler(buttonItemStyle_Click);
                this.buttonItemStyle.SubItems.Add(buttonItemStyle);
            }

            var styleColorPicker = new ColorPickerDropDown() { Text = "StyleColorTint", BeginGroup = true, SelectedColor = styleManager1.ManagerColorTint };
            styleColorPicker.SelectedColorChanged += new EventHandler(styleColorPicker_SelectedColorChanged);
            buttonItemStyle.SubItems.Add(styleColorPicker);
        }

        private void buttonItemStyle_Click(object sender, EventArgs e)
        {
            var style = (eStyle)((sender as ButtonItem).Tag);
            styleManager1.ManagerStyle = style;
            UpdateButtonItemStyles();
            ConfigManager.Reload();
            WcR2Config.Default.MainStyle = style;
            ConfigManager.Save();
        }

        private void UpdateButtonItemStyles()
        {
            foreach (BaseItem item in buttonItemStyle.SubItems)
            {
                ButtonItem buttonItem = item as ButtonItem;
                if (buttonItem != null)
                {
                    buttonItem.Checked = (buttonItem.Tag as eStyle?) == styleManager1.ManagerStyle;
                }
            }

            if (styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark)
            {
                this.elementStyle1.TextColor = System.Drawing.Color.LightGray;
                this.elementStyle2.TextColor = System.Drawing.Color.LightGray;
                this.elementStyle3.TextColor = System.Drawing.Color.LightGray;
                this.listViewExWzDetail.BackColor = System.Drawing.Color.FromArgb(-13816528);
                this.listViewExWzDetail.ForeColor = System.Drawing.Color.LightGray;
                this.listViewExWzDetail.GridLines = false;
                this.listViewExString.BackColor = System.Drawing.Color.FromArgb(-13816528);
                this.listViewExString.ForeColor = System.Drawing.Color.LightGray;
                this.listViewExString.GridLines = false;
                this.pictureBoxEx1.BackColor = System.Drawing.Color.FromArgb(-13816528);
                this.pictureBoxEx1.PictureBoxInfoText = Microsoft.Xna.Framework.Color.LightGray;
                //this.chkEnableDarkMode.Checked = true;
                this.clbRootNode.BackColor = System.Drawing.Color.FromArgb(-13816528);
                this.clbRootNode.ForeColor = System.Drawing.Color.LightGray;
            }
            else
            {
                this.elementStyle1.TextColor = System.Drawing.SystemColors.ControlText;
                this.elementStyle2.TextColor = System.Drawing.SystemColors.ControlText;
                this.elementStyle3.TextColor = System.Drawing.SystemColors.ControlText;
                this.listViewExWzDetail.BackColor = System.Drawing.Color.White;
                this.listViewExWzDetail.ForeColor = System.Drawing.Color.Black;
                this.listViewExWzDetail.GridLines = true;
                this.listViewExString.BackColor = System.Drawing.Color.White;
                this.listViewExString.ForeColor = System.Drawing.Color.Black;
                this.listViewExString.GridLines = true;
                this.pictureBoxEx1.BackColor = System.Drawing.Color.White;
                this.pictureBoxEx1.PictureBoxInfoText = Microsoft.Xna.Framework.Color.Black;
                //this.chkEnableDarkMode.Checked = false;
                this.clbRootNode.BackColor = System.Drawing.Color.White;
                this.clbRootNode.ForeColor = System.Drawing.Color.Black;
            }

            // 讓外掛（例如 MapleStoryDB2）能跟著切換配色。
            this.mainStyleChanged?.Invoke(this, EventArgs.Empty);
        }

        private void styleColorPicker_SelectedColorChanged(object sender, EventArgs e)
        {
            var color = (sender as ColorPickerDropDown).SelectedColor;
            styleManager1.ManagerColorTint = color;
            ConfigManager.Reload();
            WcR2Config.Default.MainStyleColor = color;
            ConfigManager.Save();
        }
        #endregion

        #region 读取wz相关方法
        private Node createNode(Wz_Node wzNode)
        {
            if (wzNode == null)
                return null;

            Node parentNode = new Node(wzNode.Text) { Tag = new WeakReference(wzNode) };
            foreach (Wz_Node subNode in wzNode.Nodes)
            {
                Node subTreeNode = createNode(subNode);
                if (subTreeNode != null)
                    parentNode.Nodes.Add(subTreeNode);
            }
            return parentNode;
        }

        private void sortWzNode(Wz_Node wzNode)
        {
            this.sortWzNode(wzNode, WcR2Config.Default.SortWzByImgID);
        }

        private void sortWzNode(Wz_Node wzNode, bool sortByImgID)
        {
            if (wzNode.Nodes.Count > 1)
            {
                if (sortByImgID)
                {
                    wzNode.Nodes.SortByImgID();
                }
                else
                {
                    wzNode.Nodes.Sort();
                }
            }
            foreach (Wz_Node subNode in wzNode.Nodes)
            {
                sortWzNode(subNode, sortByImgID);
            }
        }
        #endregion

        #region wz提取右侧
        private void cmbItemAniNames_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (this.cmbItemAniNames.SelectedIndex > -1 && this.pictureBoxEx1.Items.Count > 0)
            {
                if (this.pictureBoxEx1.Items[0] is ISpineAnimator aniItem)
                {
                    string aniName = this.cmbItemAniNames.SelectedItem as string;
                    aniItem.SelectedAnimationName = aniName;
                    this.cmbItemAniNames.Tooltip = aniName;
                }
                else if (this.pictureBoxEx1.Items[0] is FrameAnimator frameAni && this.cmbItemAniNames.SelectedItem is int selectedpage)
                {
                    if (frameAni.Data.Frames.Count == 1)
                    {
                        var png = frameAni.Data.Frames[0].Png;
                        if (png != null && png.ActualPages > 1 && 0 <= selectedpage && selectedpage < png.ActualPages)
                        {
                            this.pictureBoxEx1.ShowImage(png, selectedpage);
                        }
                    }
                }
                this.pictureBoxEx1.UpdateLength(0);
            }
        }

        private void cmbItemSkins_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (this.cmbItemSkins.SelectedIndex > -1 && this.pictureBoxEx1.Items.Count > 0)
            {
                if (this.pictureBoxEx1.Items[0] is ISpineAnimator aniItem)
                {
                    string skinName = this.cmbItemSkins.SelectedItem as string;
                    aniItem.SelectedSkin = skinName;
                    this.cmbItemSkins.Tooltip = skinName;
                }
                this.pictureBoxEx1.UpdateLength(0);
            }
        }

        private void buttonItemSaveImage_Click(object sender, EventArgs e)
        {
            this.OnSaveImage(false);
        }

        private void buttonItemSaveWithOptions_Click(object sender, EventArgs e)
        {
            this.OnSaveImage(true);
        }

        private Node handleUol(Node currentNode, string uolString)
        {
            if (currentNode == null || currentNode.Parent == null || string.IsNullOrEmpty(uolString))
                return null;
            string[] dirs = uolString.Split('/');
            currentNode = currentNode.Parent;

            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i];
                if (dir == "..")
                {
                    currentNode = currentNode.Parent;
                }
                else
                {
                    bool find = false;
                    foreach (Node child in currentNode.Nodes)
                    {
                        if (child.Text == dir)
                        {
                            currentNode = child;
                            find = true;
                            break;
                        }
                    }
                    if (!find)
                        currentNode = null;
                }
                if (currentNode == null)
                    return null;
            }
            return currentNode;
        }

        private void labelItemAutoSaveFolder_Click(object sender, EventArgs e)
        {
            string dir = ImageHandlerConfig.Default.AutoSavePictureFolder;
            if (!string.IsNullOrEmpty(dir))
            {
                System.Diagnostics.Process.Start("explorer.exe", dir);
            }
        }

        private void buttonItemGif_Click(object sender, EventArgs e)
        {
            if (advTree3.SelectedNode == null)
                return;

            Wz_Node node = advTree3.SelectedNode.AsWzNode();
            string aniName = GetSelectedNodeImageName();
            if (this.pictureBoxEx1.IsPaused)
            {
                ResumePictureBox();
            }

            //添加到动画控件
            var spineDetectResult = SpineLoader.Detect(node);
            if (spineDetectResult.Success)
            {
                var spineData = this.pictureBoxEx1.LoadSpineAnimation(spineDetectResult);

                if (spineData != null)
                {
                    this.pictureBoxEx1.ShowAnimation(spineData);
                    var aniItem = this.pictureBoxEx1.Items[0] as ISpineAnimator;

                    this.cmbItemAniNames.Items.Clear();
                    this.cmbItemAniNames.Items.Add("");
                    this.cmbItemAniNames.Items.AddRange(aniItem.Animations.ToArray());
                    this.cmbItemAniNames.SelectedIndex = 0;

                    this.cmbItemSkins.Visible = true;
                    this.cmbItemSkins.Items.Clear();
                    this.cmbItemSkins.Items.AddRange(aniItem.Skins.ToArray());
                    this.cmbItemSkins.SelectedIndex = aniItem.Skins.IndexOf(aniItem.SelectedSkin);
                }
            }
            else if (node.Value is Wz_Video)
            {
                var origin = node.FindNodeByPath("origin").GetValueEx<Wz_Vector>(null);
                var videoFrameData = this.pictureBoxEx1.LoadVideo(node.Value as Wz_Video, origin);

                if (videoFrameData != null)
                {
                    this.pictureBoxEx1.ShowAnimation(videoFrameData);
                    this.cmbItemAniNames.Items.Clear();
                    this.cmbItemSkins.Visible = false;
                }
            }
            else
            {
                var options = (sender == this.buttonItemExtractGifEx) ? FrameAnimationCreatingOptions.ScanAllChildrenFrames: default;
                var frameData = this.pictureBoxEx1.LoadFrameAnimation(node, options);

                if (frameData != null)
                {
                    this.pictureBoxEx1.ShowAnimation(frameData);
                    this.cmbItemAniNames.Items.Clear();
                    this.cmbItemSkins.Visible = false;
                }
                else
                {
                    var multiData = this.pictureBoxEx1.LoadMultiFrameAnimation(node);

                    if (multiData != null)
                    {
                        this.pictureBoxEx1.ShowAnimation(multiData);
                        var aniItem = this.pictureBoxEx1.Items[0] as Animation.MultiFrameAnimator;

                        this.cmbItemAniNames.Items.Clear();
                        this.cmbItemAniNames.Items.AddRange(aniItem.Animations.ToArray());
                        this.cmbItemAniNames.SelectedIndex = 0;
                    }
                }
            }
            this.pictureBoxEx1.PictureName = aniName;
        }

        private void buttonItemGif2_Click(object sender, EventArgs e)
        {
            // code from buttonItemGif_Click()
            // Todo: reimplement overall overlay feature
            // keep each animation item instead of merge them into one
            if (advTree3.SelectedNode == null)
                return;

            Wz_Node node = advTree3.SelectedNode.AsWzNode();
            string aniName = "ネスト_" + GetSelectedNodeImageName();
            if (this.pictureBoxEx1.IsPaused)
            {
                ResumePictureBox();
            }

            if (node.Value is Wz_Png || node.Value is IWzPngSource)
            {
                var pngFrameData = this.pictureBoxEx1.LoadPngFrameAnimation(node);

                if (pngFrameData != null)
                {
                    this.pictureBoxEx1.ShowOverlayAnimation(pngFrameData, isPngFrameAni: true);
                    this.cmbItemAniNames.Items.Clear();
                    this.cmbItemSkins.Visible = false;
                    this.pictureBoxEx1.PictureName = aniName;
                }

                return;
            }
            else if (node.Value is Wz_Video)
            {
                var origin = node.FindNodeByPath("origin").GetValueEx<Wz_Vector>(null);
                var videoFrameData = this.pictureBoxEx1.LoadVideo(node.Value as Wz_Video, origin);

                if (videoFrameData != null)
                {
                    this.pictureBoxEx1.ShowOverlayAnimation(videoFrameData);
                    this.cmbItemAniNames.Items.Clear();
                    this.cmbItemSkins.Visible = false;
                    this.pictureBoxEx1.PictureName = aniName;
                }

                return;
            }

            var spineDetectResult = SpineLoader.Detect(node);
            if (spineDetectResult.Success)
            {
                var spineData = this.pictureBoxEx1.LoadSpineAnimation(spineDetectResult);

                if (spineData != null)
                {
                    var aniItem = spineData.CreateAnimator() as AnimationItem;

                    var frmOverlayAniOptions = new FrmOverlaySpineOptions(aniItem);
                    var name = "";
                    var skin = "";
                    var delay = 0;

                    if (frmOverlayAniOptions.ShowDialog() == DialogResult.OK)
                    {
                        frmOverlayAniOptions.GetValues(out name, out skin, out delay);
                        this.pictureBoxEx1.ShowSpineOverlayAnimation(aniItem, delay);
                        this.cmbItemAniNames.Items.Clear();
                        this.cmbItemSkins.Visible = false;
                        this.pictureBoxEx1.PictureName = $"{aniName}_{name}";
                    }
                    else
                    {
                        this.pictureBoxEx1.DisposeAnimationItem(aniItem);
                    }

                    /*
                    var frameData = this.pictureBoxEx1.ConvertSpineToFrameAnimation(aniItem, delay);

                    if (frameData != null)
                    {
                        this.pictureBoxEx1.ShowOverlayAnimation(frameData);
                        this.cmbItemAniNames.Items.Clear();
                        this.cmbItemSkins.Visible = false;
                        this.pictureBoxEx1.PictureName = name;
                    }
                    */
                }
                return;
            }
            else
            {
                var options = (sender == this.buttonOverlayExtractGifEx) ? FrameAnimationCreatingOptions.ScanAllChildrenFrames : default;
                var frameData = this.pictureBoxEx1.LoadFrameAnimation(node, options);

                if (frameData != null)
                {
                    this.pictureBoxEx1.ShowOverlayAnimation(frameData);
                    this.cmbItemAniNames.Items.Clear();
                    this.cmbItemSkins.Visible = false;
                    this.pictureBoxEx1.PictureName = aniName;
                }
                else
                {
                    var multiData = this.pictureBoxEx1.LoadMultiFrameAnimation(node);

                    if (multiData != null)
                    {
                        var aniItem = new MultiFrameAnimator(multiData);

                        var frmOverlayAniOptions = new FrmOverlaySpineOptions(aniItem);
                        var name = "";
                        var skin = "";
                        var delay = 0;

                        if (frmOverlayAniOptions.ShowDialog() == DialogResult.OK)
                        {
                            frmOverlayAniOptions.GetValues(out name, out skin, out delay);

                            foreach (var kv_frames in aniItem.Data.Frames)
                            {
                                var selectedFrameData = new FrameAnimationData(kv_frames.Value);
                                if (kv_frames.Key == name)
                                {
                                    this.pictureBoxEx1.ShowOverlayAnimation(new FrameAnimationData(aniItem.Data.Frames[name]), multiFrameInfo: name);
                                    this.cmbItemAniNames.Items.Clear();
                                    this.cmbItemSkins.Visible = false;
                                    this.pictureBoxEx1.PictureName = $"{aniName}_{name}";
                                }
                                else
                                {
                                    this.pictureBoxEx1.DisposeAnimationItem(new FrameAnimator(selectedFrameData));
                                }
                            }
                        }
                        else
                        {
                            this.pictureBoxEx1.DisposeAnimationItem(aniItem);
                        }

                        /*
                        foreach (var kv_frames in multiData.Frames)
                        {
                            var selectedFrameData = new FrameAnimationData(kv_frames.Value);

                            this.pictureBoxEx1.ShowOverlayAnimation(selectedFrameData, multiFrameInfo: kv_frames.Key);
                        }
                        this.cmbItemAniNames.Items.Clear();
                        this.cmbItemSkins.Visible = false;
                        this.pictureBoxEx1.PictureName = aniName;
                        */
                    }

                    return;
                }
            }
            //this.pictureBoxEx1.PictureName = aniName;
        }

        private void OverlayMultiFrameWithKey(object sender, EventArgs e)
        {
            if (advTree3.SelectedNode == null)
                return;

            Wz_Node node = advTree3.SelectedNode.AsWzNode();
            string aniName = "ネスト_" + GetSelectedNodeImageName();

            if ((sender as ButtonItem).Name != aniName)
            {
                MessageBoxEx.Show("ロードされたマルチフレームのリストと現在選択されているノードが一致しません。", "エラー");
                return;
            }

            var multiData = this.pictureBoxEx1.LoadMultiFrameAnimation(node);
            var key = (sender as ButtonItem).Text;

            if (multiData != null && multiData.Frames.ContainsKey(key))
            {
                var selectedFrameData = new FrameAnimationData(multiData.Frames[key]);
                this.pictureBoxEx1.ShowOverlayAnimation(selectedFrameData, multiFrameInfo: key);
                this.cmbItemAniNames.Items.Clear();
                this.cmbItemSkins.Visible = false;
                this.pictureBoxEx1.PictureName = aniName;
            }

            return;
        }

        private string GetSelectedNodeImageName()
        {
            Wz_Node node = advTree3.SelectedNode.AsWzNode();

            string aniName;
            switch (ImageHandlerConfig.Default.ImageNameMethod.Value)
            {
                default:
                case ImageNameMethod.Default:
                    advTree3.PathSeparator = ".";
                    aniName = advTree3.SelectedNode.FullPath;
                    break;

                case ImageNameMethod.PathToImage:
                    aniName = node.FullPath.Replace('\\', '.');
                    break;

                case ImageNameMethod.PathToWz:
                    aniName = node.FullPathToFile.Replace('\\', '.');
                    break;
            }

            return aniName;
        }

        private void buttonItemGifSetting_Click(object sender, EventArgs e)
        {
            FrmGifSetting frm = new FrmGifSetting();
            frm.Load(ImageHandlerConfig.Default);
            frm.FFmpegBinPathHint = FFmpegEncoder.DefaultExecutionFileName;
            frm.FFmpegArgumentHint = FFmpegEncoder.DefaultArgumentFormat;
            frm.FFmpegDefaultExtensionHint = FFmpegEncoder.DefaultOutputFileExtension;
            if (frm.ShowDialog() == DialogResult.OK)
            {
                ConfigManager.Reload();
                frm.Save(ImageHandlerConfig.Default);
                ConfigManager.Save();
            }
        }

        private void buttonDisableOverlayAni_Click(object sender, EventArgs e)
        {
            if (this.pictureBoxEx1.ShowOverlayAni)
            {
                this.pictureBoxEx1.ShowOverlayAni = false;
                this.pictureBoxEx1.DisposeItemList();
            }
        }

        private void buttonHitboxOverlay_Click(object sender, EventArgs e)
        {
            if (this.pictureBoxEx1.ShowOverlayAni)
            {
                Wz_Node node = advTree3.SelectedNode?.AsWzNode() ?? null;
                var frameData = this.pictureBoxEx1.LoadFrameAnimation(node, loadTexture: false);
                this.pictureBoxEx1.AddHitboxOverlay(frameData);
            }
        }

        private void buttonLoadMultiFrameAniList_Click(object sender, EventArgs e)
        {
            if (advTree3.SelectedNode == null)
                return;

            Wz_Node node = advTree3.SelectedNode.AsWzNode();
            string aniNameKey = "ネスト_" + GetSelectedNodeImageName();

            if ((sender as ButtonItem).Name == aniNameKey)
            {
                return;
            }

            this.buttonLoadMultiFrameAniList.SubItems.Clear();
            (sender as ButtonItem).Name = aniNameKey;

            var list = MultiFrameAnimationData.CreateListFromNode(node, PluginBase.PluginManager.FindWz);
            if (list.Count > 0)
            {
                this.buttonLoadMultiFrameAniList.SubItems.AddRange(list.Select(item =>
                {
                    var buttonItem = new DevComponents.DotNetBar.ButtonItem();
                    buttonItem.Name = aniNameKey;
                    buttonItem.Text = item;
                    buttonItem.Click += new System.EventHandler(this.OverlayMultiFrameWithKey);
                    return buttonItem as BaseItem;
                }).ToArray());
            }
        }

        private void buttonItemAutoSave_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            ImageHandlerConfig.Default.AutoSaveEnabled = buttonItemAutoSave.Checked;
            ConfigManager.Save();
        }

        private void buttonItemAutoSaveFolder_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "画像を自動的に保存する保存先フォルダを選択します。";
                dlg.SelectedPath = ImageHandlerConfig.Default.AutoSavePictureFolder;
                if (DialogResult.OK == dlg.ShowDialog())
                {
                    labelItemAutoSaveFolder.Text = dlg.SelectedPath;
                    ConfigManager.Reload();
                    ImageHandlerConfig.Default.AutoSavePictureFolder = dlg.SelectedPath;
                    ConfigManager.Save();
                }
            }
        }

        private void buttonCaptureAni_Click(object sender, EventArgs e)
        {
            if (this.pictureBoxEx1.Items.Count <= 0) return;

            FrmCaptureAniOptions FrmAniCaptureOptions = new FrmCaptureAniOptions(this.pictureBoxEx1.MaxLength);
            CaptureAniOptions options = new CaptureAniOptions();

            if (FrmAniCaptureOptions.ShowDialog() == DialogResult.OK)
            {
                options = FrmAniCaptureOptions.GetValues();
            }
            else
            {
                return;
            }

            var clonedAniItem = this.pictureBoxEx1.Items.Select(aniItem => (AnimationItem)aniItem.Clone());
            var aniItemTime = this.pictureBoxEx1.ItemTimes;
            FrameAnimationData frameData = this.pictureBoxEx1.CaptureAnimation(clonedAniItem, aniItemTime, options.CaptureTime);

            if (frameData != null && frameData.Frames.Count == 1)
            {
                this.OnSavePngFile(frameData.Frames[0], captureTime: options.CaptureTime.ToString());
                this.pictureBoxEx1.DisposeAnimationItem(new FrameAnimator(frameData));
            }
            else
            {
                labelItemStatus.Text = "画像の保存に失敗しました";
            }
        }

        private void buttonItemPBPlay_Click(object sender, EventArgs e)
        {
            if (this.pictureBoxEx1.Items.Count <= 0)
            {
                return;
            }
            if (this.pictureBoxEx1.IsPlaying)
            {
                PausePictureBox();
            }
            else
            {
                ResumePictureBox();
            }
        }

        private void PausePictureBox()
        {
            this.pictureBoxEx1.DoPause();
            this.buttonItemPBPlay.Image = global::WzComparerR2.Properties.Resources.Play;
            this.buttonItemPBPlay.Tooltip = "再生";
            this.buttonItemPBGA1.Enabled = true;
            this.buttonItemPBGA2.Enabled = true;
            this.buttonItemPBGB1.Enabled = true;
            this.buttonItemPBGB2.Enabled = true;
        }

        private void ResumePictureBox()
        {
            this.pictureBoxEx1.DoResume();
            this.buttonItemPBPlay.Image = global::WzComparerR2.Properties.Resources.Pause;
            this.buttonItemPBPlay.Tooltip = "中断";
            this.buttonItemPBGA1.Enabled = false;
            this.buttonItemPBGA2.Enabled = false;
            this.buttonItemPBGB1.Enabled = false;
            this.buttonItemPBGB2.Enabled = false;
        }

        private void buttonItemPBGA1_Click(object sender, EventArgs e)
        {
            if (this.pictureBoxEx1.Items.Count <= 0)
            {
                return;
            }
            this.pictureBoxEx1.DoTimeUpdate(30);
        }

        private void buttonItemPBGA2_Click(object sender, EventArgs e)
        {
            if (this.pictureBoxEx1.Items.Count <= 0)
            {
                return;
            }
            this.pictureBoxEx1.DoTimeUpdate(360);
        }

        private void buttonItemPBGB1_Click(object sender, EventArgs e)
        {
            if (this.pictureBoxEx1.Items.Count <= 0)
            {
                return;
            }
            this.pictureBoxEx1.DoTimeUpdate(-30);
        }

        private void buttonItemPBGB2_Click(object sender, EventArgs e)
        {
            if (this.pictureBoxEx1.Items.Count <= 0)
            {
                return;
            }
            this.pictureBoxEx1.DoTimeUpdate(-360);
        }

        private void OnSaveImage(bool options)
        {
            if (this.pictureBoxEx1.Items.Count <= 0)
            {
                return;
            }

            var aniItem = this.pictureBoxEx1.Items;
            var aniItemTime = this.pictureBoxEx1.ItemTimes;
            var frameData = (aniItem?.FirstOrDefault(item => item is FrameAnimator) as FrameAnimator)?.Data;
            if (aniItem.Count == 1 && frameData != null && frameData.Frames.Count == 1 
                && frameData.Frames[0].A0 == 255 && frameData.Frames[0].A1 == 255 && (frameData.Frames[0].Delay == 0 || pictureBoxEx1.ShowOverlayAni))
            {
                // save still picture as png
                this.OnSavePngFile(frameData.Frames[0]);
            }
            else if (aniItem.Count == 1 && aniItem[0] is AnimationItem singleAniItem
                && singleAniItem is ISpineAnimator && singleAniItem.Length <= 0)
            {
                this.OnSaveAnimationPngFile(singleAniItem, options);
            }
            else
            {
                // save as gif/apng
                this.OnSaveGifFile(aniItem, aniItemTime, options);
            }
        }

        private void OnSavePngFile(Frame frame, string captureTime = "")
        {
            if (frame.Png != null)
            {
                var config = ImageHandlerConfig.Default;
                int page = frame.Page;
                string pngFileName = pictureBoxEx1.PictureName + (frame.Png.ActualPages > 1 ? $".{page}" : null) + ".png";

                if (config.AutoSaveEnabled)
                {
                    pngFileName = Path.Combine(config.AutoSavePictureFolder, string.Join("_", pngFileName.Replace("/", "").Replace("\\", ".").Split(Path.GetInvalidFileNameChars(), StringSplitOptions.None)));
                }
                else
                {
                    var dlg = new SaveFileDialog();
                    dlg.Filter = "PNG (*.png)|*.png|すべてのファイル (*.*)|*.*";
                    dlg.FileName = pngFileName;
                    if (dlg.ShowDialog() != DialogResult.OK)
                    {
                        return;
                    }

                    pngFileName = dlg.FileName;
                }

                using (var bmp = frame.Png.ExtractPng(page))
                {
                    if (bmp == null)
                    {
                        // 画像を持たない canvas（例: データセットに該 sprite がない）は保存できません。
                        labelItemStatus.Text = "画像の保存に失敗しました。";
                        return;
                    }
                    bmp.Save(pngFileName, System.Drawing.Imaging.ImageFormat.Png);
                }
                labelItemStatus.Text = "保存された画像: " + pngFileName;
            }
            else if (frame.Texture != null
                && (pictureBoxEx1.ShowOverlayAni || !string.IsNullOrEmpty(captureTime) || frame.Png == null)) // 애니메이션 중첩（または Wz_Png を持たない画像）
            {
                var config = ImageHandlerConfig.Default;
                string pngFileName = string.IsNullOrEmpty(captureTime) ? pictureBoxEx1.PictureName + ".png" : $"{pictureBoxEx1.PictureName}_{captureTime}.png";

                if (config.AutoSaveEnabled)
                {
                    pngFileName = Path.Combine(config.AutoSavePictureFolder, string.Join("_", pngFileName.Replace("/", "").Replace("\\", ".").Split(Path.GetInvalidFileNameChars(), StringSplitOptions.None)));
                }
                else
                {
                    var dlg = new SaveFileDialog();
                    dlg.Filter = "PNG (*.png)|*.png|すべてのファイル (*.*)|*.*";
                    dlg.FileName = pngFileName;
                    if (dlg.ShowDialog() != DialogResult.OK)
                    {
                        return;
                    }

                    pngFileName = dlg.FileName;
                }

                byte[] frameData = new byte[frame.Texture.Width * frame.Texture.Height * 4];
                frame.Texture.GetData(frameData);
                var targetSize = new System.Drawing.Point(frame.Texture.Width, frame.Texture.Height);
                unsafe
                {
                    fixed (byte* pFrameBuffer = frameData)
                    {
                        using (var bmp = new System.Drawing.Bitmap(targetSize.X, targetSize.Y, targetSize.X * 4, System.Drawing.Imaging.PixelFormat.Format32bppArgb, new IntPtr(pFrameBuffer)))
                        {
                            bmp.Save(pngFileName, System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                }
                labelItemStatus.Text = "保存された画像: " + pngFileName;
            }
            else
            {
                labelItemStatus.Text = "画像の保存に失敗しました。";
            }
        }

        private void OnSaveAnimationPngFile(AnimationItem aniItem, bool options)
        {
            var config = ImageHandlerConfig.Default;
            string aniName = this.cmbItemAniNames.SelectedItem as string;
            string pngFileName = pictureBoxEx1.PictureName
                + (string.IsNullOrEmpty(aniName) ? "" : ("." + aniName))
                + ".png";

            if (config.AutoSaveEnabled)
            {
                pngFileName = Path.Combine(config.AutoSavePictureFolder, string.Join("_", pngFileName.Replace("/", "").Replace("\\", ".").Split(Path.GetInvalidFileNameChars(), StringSplitOptions.None)));
            }
            else
            {
                var dlg = new SaveFileDialog();
                dlg.Filter = "PNG (*.png)|*.png|すべてのファイル (*.*)|*.*";
                dlg.FileName = pngFileName;
                if (dlg.ShowDialog() != DialogResult.OK)
                {
                    return;
                }
                pngFileName = dlg.FileName;
            }

            var clonedAniItem = (AnimationItem)aniItem.Clone();
            if (this.pictureBoxEx1.SaveAsPng(clonedAniItem, pngFileName, config, options))
            {
                labelItemStatus.Text = "保存された画像: " + pngFileName;
            }
        }

        private void OnSaveGifFile(IEnumerable<AnimationItem> aniItem, IEnumerable<Tuple<int, int>> aniItemTime, bool options)
        {
            var config = ImageHandlerConfig.Default;
            using var encoder = AnimateEncoderFactory.CreateEncoder(config);
            var cap = encoder.Compatibility;

            string aniName = this.cmbItemAniNames.SelectedItem as string;
            string aniFileName = pictureBoxEx1.PictureName
                    + (string.IsNullOrEmpty(aniName) ? "" : ("." + aniName))
                    + cap.DefaultExtension;

            if (config.AutoSaveEnabled)
            {
                var fullFileName = Path.Combine(config.AutoSavePictureFolder, string.Join("_", aniFileName.Replace("/", "").Replace("\\", ".").Split(Path.GetInvalidFileNameChars(), StringSplitOptions.None)));
                int i = 1;
                while (File.Exists(fullFileName))
                {
                    fullFileName = Path.Combine(config.AutoSavePictureFolder, string.Format("{0}({1}){2}",
                        Path.GetFileNameWithoutExtension(aniFileName), i, Path.GetExtension(aniFileName)));
                    i++;
                }
                aniFileName = fullFileName;
            }
            else
            {
                var dlg = new SaveFileDialog();
                string extensionFilter = string.Join(";", cap.SupportedExtensions.Select(ext => $"*{ext}"));
                dlg.Filter = string.Format("{0} (*{1})|*{1}|すべてのファイル (*.*)|*.*", encoder.Name, extensionFilter);
                dlg.FileName = aniFileName;

                if (dlg.ShowDialog() != DialogResult.OK)
                {
                    return;
                }
                aniFileName = dlg.FileName;
            }

            var clonedAniItem = aniItem.Select(aniItem => (AnimationItem)aniItem.Clone());
            if (this.pictureBoxEx1.SaveAsGif(clonedAniItem, aniItemTime, aniFileName, config, encoder, options))
            {
                labelItemStatus.Text = "保存された画像: " + aniFileName;
            }
        }
        #endregion

        #region File菜单的事件
        private void btnItemOpenWz_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = LocalizedString_JP.MAINFORM_OPENWZDLG_TITLE;
                dlg.Filter = LocalizedString_JP.MAINFORM_OPENWZDLG_FILTER;
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    Task.Run(() => openWz(dlg.FileName));
                }
            }
        }

        private async void openWz(string wzFilePath)
        {
            foreach (Wz_Structure wzs in openedWz)
            {
                // マイナーパッチ適用済みの Base.wz は、パッチなしの同じファイルを別途開けるよう除外します。
                if (wzs.MinorPatchNames.Count > 0)
                {
                    continue;
                }
                foreach (Wz_File wz_f in wzs.wz_files)
                {
                    if (string.Compare(wz_f.Header.FileName, wzFilePath, true) == 0)
                    {
                        MessageBoxEx.Show(this, LocalizedString_JP.MAINFORM_OPENWZDLG_ALREADYOPENED, LocalizedString_JP.COMMON_ERROR);
                        return;
                    }
                }
            }

            Wz_Structure wz = new Wz_Structure();
            QueryPerformance.Start();
            labelItemStatus.Text = $"読み込み中: {wzFilePath}";
            advTree1.BeginUpdate();
            try
            {
                btnItemOpenWz.Enabled = false;
                btnItemOpenImg.Enabled = false;
                btnItemOpenUnityFolder.Enabled = false;
                buttonItemClose.Enabled = false;
                buttonItemCloseAll.Enabled = false;
                buttonItemSearchWz.Enabled = false;
                buttonItemSearchString.Enabled = false;
                galleryContainerRecent.Enabled = false;
                string[] msFileExtensions = { ".ms", ".mn" };
                if (msFileExtensions.Any(ext => string.Equals(Path.GetExtension(wzFilePath), ext, StringComparison.OrdinalIgnoreCase)))
                {
                    wz.LoadMsFile(wzFilePath);
                }
                else if (wz.IsKMST1125WzFormat(wzFilePath))
                {
                    wz.LoadKMST1125DataWz(wzFilePath);
                    if (string.Equals(Path.GetFileName(wzFilePath), "Base.wz", StringComparison.OrdinalIgnoreCase))
                    {
                        string packsDir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(wzFilePath)), "Packs");
                        if (Directory.Exists(packsDir))
                        {
                            foreach (var ext in msFileExtensions)
                            {
                                foreach (var msFile in Directory.GetFiles(packsDir, $"*{ext}"))
                                {
                                    wz.LoadMsFile(msFile);
                                }
                            }
                        }
                    }
                }
                else
                {
                    wz.Load(wzFilePath, true);
                }

                if (WcR2Config.Default.SortWzOnOpened)
                {
                    sortWzNode(wz.WzNode);
                }
                Node node = createNode(wz.WzNode);
                node.Expand();
                advTree1.Nodes.Add(node);
                this.openedWz.Add(wz);
                OnWzOpened(new WzStructureEventArgs(wz)); //触发事件
                if (!this.stringLinker.HasValues)
                {
                    this.LoadStringLinker();
                }
                QueryPerformance.End();
                labelItemStatus.Text = (this.stringLinker.HasValues ? "ファイルがロードされました。 時間が経過した：" : "ファイルは読み込まれましたが、文字列テーブルを初期化できません。時間が経過した：") + (Math.Round(QueryPerformance.GetLastInterval(), 4) * 1000) + "ミリ秒、" + wz.img_number + " IMG";

                ConfigManager.Reload();
                this.AddRecentDocument(wzFilePath);
            }
            catch (FileNotFoundException)
            {
                MessageBoxEx.Show(this, LocalizedString_JP.MAINFORM_COMMON_FILENOTFOUND, LocalizedString_JP.COMMON_ERROR);
                this.RemoveRecentDocument(wzFilePath);
            }
            catch (Exception ex)
            {
                MessageBoxEx.Show(this, ex.ToString(), LocalizedString_JP.COMMON_ERROR);
                wz.Clear();
            }
            finally
            {
                btnItemOpenWz.Enabled = true;
                btnItemOpenImg.Enabled = true;
                btnItemOpenUnityFolder.Enabled = true;
                buttonItemClose.Enabled = true;
                buttonItemCloseAll.Enabled = true;
                buttonItemSearchWz.Enabled = true;
                buttonItemSearchString.Enabled = true;
                galleryContainerRecent.Enabled = true;
                advTree1.EndUpdate();
            }
        }

        private void btnItemOpenImg_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "メイプルストーリーIMGファイルを選択してください。";
                dlg.Filter = "*.img;Data.wz (マイナー修正ファイル)|*.img;Data.wz|*.wz|*.wz";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    Task.Run(() => openImg(dlg.FileName));
                }
            }
        }

        private async void openImg(string imgFileName)
        {
            foreach (Wz_Structure wzs in openedWz)
            {
                foreach (Wz_File wz_f in wzs.wz_files)
                {
                    if (StringComparer.OrdinalIgnoreCase.Equals(wz_f.Header.FileName, imgFileName))
                    {
                        MessageBoxEx.Show("このWZファイルはすでに開かれています。", LocalizedString_JP.COMMON_ERROR);
                        return;
                    }
                }
            }

            Wz_Structure wz = new Wz_Structure();
            var sw = Stopwatch.StartNew();
            labelItemStatus.Text = $"読み込み中: {imgFileName}";
            advTree1.BeginUpdate();
            try
            {
                btnItemOpenWz.Enabled = false;
                btnItemOpenImg.Enabled = false;
                btnItemOpenUnityFolder.Enabled = false;
                buttonItemClose.Enabled = false;
                buttonItemCloseAll.Enabled = false;
                buttonItemSearchWz.Enabled = false;
                buttonItemSearchString.Enabled = false;
                galleryContainerRecent.Enabled = false;
                wz.LoadImg(imgFileName);

                Node node = createNode(wz.WzNode);
                node.Expand();
                advTree1.Nodes.Add(node);
                this.openedWz.Add(wz);
                OnWzOpened(new WzStructureEventArgs(wz)); //触发事件
                sw.Stop();
                labelItemStatus.Text = $"IMGファイルを開きました。 時間が経過した：{sw.ElapsedMilliseconds}ミリ秒";
                refreshRecentDocItems();
            }
            catch (FileNotFoundException)
            {
                MessageBoxEx.Show(LocalizedString_JP.MAINFORM_COMMON_FILENOTFOUND, LocalizedString_JP.COMMON_ERROR);
            }
            catch (Exception ex)
            {
                MessageBoxEx.Show(ex.ToString(), LocalizedString_JP.COMMON_ERROR);
                wz.Clear();
            }
            finally
            {
                btnItemOpenWz.Enabled = true;
                btnItemOpenImg.Enabled = true;
                btnItemOpenUnityFolder.Enabled = true;
                buttonItemClose.Enabled = true;
                buttonItemCloseAll.Enabled = true;
                buttonItemSearchWz.Enabled = true;
                buttonItemSearchString.Enabled = true;
                galleryContainerRecent.Enabled = true;
                advTree1.EndUpdate();
            }
        }

        private void btnItemOpenUnityFolder_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "フォルダ「Maplestory_Classic_Data」、または *.bundle を含むフォルダー（StreamingAssets/aa など）を選択してください。";
                dlg.ShowNewFolderButton = false;
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    Task.Run(() => openUnityFolder(dlg.SelectedPath));
                }
            }
        }

        private void openUnityFolder(string assetFolderPath)
        {
            string sourcePath = NormalizeRecentPath(assetFolderPath);
            if (this.openedUnitySources.Values.Any(document =>
                string.Equals(NormalizeRecentPath(document.SourcePath), sourcePath, StringComparison.OrdinalIgnoreCase)
                || string.Equals(NormalizeRecentPath(document.Source.Catalog.RootPath), sourcePath, StringComparison.OrdinalIgnoreCase)))
            {
                MessageBoxEx.Show(this, "このUnityアセットフォルダーはすでに開かれています。", LocalizedString_JP.COMMON_ERROR);
                return;
            }

            labelItemStatus.Text = $"読み込み中: {assetFolderPath}";
            advTree1.BeginUpdate();
            ClassicWzSource unitySource = null;
            try
            {
                btnItemOpenWz.Enabled = false;
                btnItemOpenImg.Enabled = false;
                btnItemOpenUnityFolder.Enabled = false;
                buttonItemClose.Enabled = false;
                buttonItemCloseAll.Enabled = false;
                buttonItemSearchWz.Enabled = false;
                buttonItemSearchString.Enabled = false;
                galleryContainerRecent.Enabled = false;

                var sw = Stopwatch.StartNew();
                unitySource = ClassicWzSource.Open(assetFolderPath);
                int bundleCount = unitySource.Catalog.Bundles.Count;

                // 多地域のデータセット: 優先する地域コード（文字列テーブルと画像アトラスのロケール）を選択させます。
                // openUnityFolder はバックグラウンドスレッドで実行されるため、ダイアログは UI スレッドに戻して表示する必要があります。
                if (unitySource.Locales.Count > 1)
                {
                    string selectedLocale = null;
                    bool cancelled = false;
                    this.Invoke(new Action(() =>
                    {
                        using (FrmSelectUnityLocale dialog = new FrmSelectUnityLocale(
                            unitySource.Locales,
                            this.lastUnityLocale ?? unitySource.Locale,
                            assetFolderPath,
                            styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark))
                        {
                            if (dialog.ShowDialog(this) == DialogResult.OK)
                            {
                                selectedLocale = dialog.SelectedLocale;
                            }
                            else
                            {
                                cancelled = true;
                            }
                        }
                    }));
                    if (cancelled || selectedLocale == null)
                    {
                        unitySource.Dispose();
                        unitySource = null;
                        labelItemStatus.Text = "読み込みをキャンセルしました。";
                        return;
                    }
                    this.lastUnityLocale = selectedLocale;
                    unitySource.Locale = selectedLocale;
                }
                string loadedLocale = unitySource.Locale;
                int entryCount = unitySource.Catalog.Entries.Count;
                string unitySourceRootPath = unitySource.Catalog.RootPath;
                UnityClientInfo clientInfo = unitySource.ClientInfo;

                // String/<region>/<category> 整理成 String.wz 的節點形狀；失敗不阻擋資料集開啟。
                ClassicStringLinkerTables stringTables = null;
                string stringTableError = null;
                try
                {
                    stringTables = unitySource.StringTables;
                }
                catch (Exception ex)
                {
                    stringTableError = ex.Message;
                }

                // img 內容延後到選取時才解碼（UnityWzImage.AsWzNode），避免一次載入整個資料集。
                Wz_Node rootNode = ClassicWzBridge.CreateCatalogNode(unitySource, false, false);
                Node treeNode = createNode(rootNode);
                treeNode.Expand();
                advTree1.Nodes.Add(treeNode);
                this.openedUnitySources.Add(treeNode, new UnityAssetDocument(unitySource, rootNode, assetFolderPath)
                {
                    TreeNode = treeNode,
                    StringTables = stringTables,
                });
                unitySource = null; // 所有權轉移到 openedUnitySources

                if (!this.stringLinker.HasValues)
                {
                    this.LoadStringLinker();
                }

                this.AddRecentDocument(UnityRecentPrefix + assetFolderPath);

                sw.Stop();
                string clientText = clientInfo == null ? null : clientInfo.DisplayName;
                if (!string.IsNullOrEmpty(clientInfo?.EngineVersion))
                {
                    clientText = (clientText == null ? null : clientText + "、")
                        + "Unity " + clientInfo.EngineVersion;
                }
                // 選択したフォルダーと実際の bundle フォルダーが違う場合（aa 直下やクライアント直下を選んだ場合）は明示します。
                string bundleFolderText = null;
                string resolvedBundleFolder = unitySourceRootPath;
                if (!string.IsNullOrEmpty(resolvedBundleFolder)
                    && !string.Equals(
                        System.IO.Path.GetFullPath(resolvedBundleFolder).TrimEnd('\\'),
                        System.IO.Path.GetFullPath(assetFolderPath).TrimEnd('\\'),
                        StringComparison.OrdinalIgnoreCase))
                {
                    bundleFolderText = System.IO.Path.GetFileName(resolvedBundleFolder);
                }
                labelItemStatus.Text = $"Unityアセットフォルダーを開きました。 時間が経過した：{sw.ElapsedMilliseconds}ミリ秒、"
                    + $"{entryCount} エントリ、{bundleCount} バンドル、地域: {loadedLocale}"
                    + (bundleFolderText == null ? null : "、bundle: " + bundleFolderText)
                    + (string.IsNullOrEmpty(clientText) ? null : "、クライアント: " + clientText)
                    + (stringTableError == null ? null : "、文字列テーブル読込失敗: " + stringTableError);
            }
            catch (Exception ex)
            {
                if (ex is DirectoryNotFoundException || ex is ClassicAssetException)
                {
                    // フォルダーが移動・削除された場合は最近使った項目から取り除きます。
                    this.RemoveRecentDocument(UnityRecentPrefix + assetFolderPath);
                }
                MessageBoxEx.Show(this, ex.ToString(), LocalizedString_JP.COMMON_ERROR);
            }
            finally
            {
                if (unitySource != null)
                {
                    unitySource.Dispose();
                }
                btnItemOpenWz.Enabled = true;
                btnItemOpenImg.Enabled = true;
                btnItemOpenUnityFolder.Enabled = true;
                buttonItemClose.Enabled = true;
                buttonItemCloseAll.Enabled = true;
                buttonItemSearchWz.Enabled = true;
                buttonItemSearchString.Enabled = true;
                galleryContainerRecent.Enabled = true;
                advTree1.EndUpdate();
            }
        }

        private void buttonItemClose_Click(object sender, EventArgs e)
        {
            if (advTree1.SelectedNode == null)
            {
                MessageBoxEx.Show(LocalizedString_JP.MAINFORM_CLOSEWZDLG_FILENOTSELECTED, LocalizedString_JP.COMMON_ERROR);
                return;
            }
            Node baseWzNode = advTree1.SelectedNode;
            while (baseWzNode.Parent != null)
                baseWzNode = baseWzNode.Parent;
            if (this.openedUnitySources.TryGetValue(baseWzNode, out UnityAssetDocument unityDocument))
            {
                advTree1.Nodes.Remove(baseWzNode);
                advTree2.ClearAndDisposeAllNodes();
                advTree3.ClearAndDisposeAllNodes();
                listViewExWzDetail.Items.Clear();
                this.openedUnitySources.Remove(baseWzNode);
                unityDocument.Source.Dispose();
                labelItemStatus.Text = "閉まっている";
                return;
            }
            if (baseWzNode.Text.ToLower() == "list.wz")
            {
                advTree1.Nodes.Remove(baseWzNode);
                labelItemStatus.Text = "List.wzは非推奨になりました。";
                return;
            }

            Wz_File wz_f = advTree1.SelectedNode.AsWzNode()?.GetNodeWzFile();
            if (wz_f == null)
            {
                MessageBoxEx.Show(LocalizedString_JP.MAINFORM_CLOSEWZDLG_FILENOTSELECTED, LocalizedString_JP.COMMON_ERROR);
                return;
            }
            Wz_Structure wz = wz_f.WzStructure;

            advTree1.Nodes.Remove(baseWzNode);

            listViewExWzDetail.Items.Clear();

            Wz_Image image = null;
            if (advTree2.Nodes.Count > 0
                && (image = advTree2.Nodes[0].AsWzNode()?.GetValue<Wz_Image>()) != null
                && image.WzFile.WzStructure == wz)
            {
                advTree2.Nodes.Clear();
            }

            if (advTree3.Nodes.Count > 0
                && (image = advTree3.Nodes[0].AsWzNode()?.GetNodeWzImage()) != null
                && image.WzFile.WzStructure == wz)
            {
                advTree3.Nodes.Clear();
            }

            OnWzClosing(new WzStructureEventArgs(wz));
            wz.Clear();
            CharaSimLoader.ClearAll();
            if (this.openedWz.Remove(wz))
                labelItemStatus.Text = "閉まっている";
            else
                labelItemStatus.Text = "WZファイルを閉じることができませんでした: 不明なエラー";
        }

        private void buttonItemCloseAll_Click(object sender, EventArgs e)
        {
            advTree1.ClearAndDisposeAllNodes();
            advTree1.ClearLayoutCellInfo();
            advTree2.ClearAndDisposeAllNodes();
            advTree2.ClearLayoutCellInfo();
            advTree3.ClearAndDisposeAllNodes();
            advTree3.ClearLayoutCellInfo();
            foreach (Wz_Structure wz in openedWz)
            {
                OnWzClosing(new WzStructureEventArgs(wz));
                wz.Clear();
            }
            openedWz.Clear();
            foreach (UnityAssetDocument unityDocument in this.openedUnitySources.Values)
            {
                unityDocument.Source.Dispose();
            }
            this.openedUnitySources.Clear();
            CharaSimLoader.ClearAll();
            stringLinker.Clear();
            labelItemStatus.Text = "すべてのファイルが閉じられています";
            GC.Collect();
        }

        private void refreshRecentDocItems()
        {
            List<BaseItem> items = new List<BaseItem>();
            foreach (BaseItem item in galleryContainerRecent.SubItems)
            {
                if (item is ButtonItem)
                {
                    items.Add(item);
                }
            }
            galleryContainerRecent.SubItems.RemoveRange(items.ToArray());
            items.Clear();

            foreach (var doc in WcR2Config.Default.RecentDocuments)
            {
                string unityFolder;
                bool isUnity = TryGetUnityRecentPath(doc, out unityFolder);
                string displayPath = isUnity ? unityFolder : doc;
                string displayName = Path.GetFileName(displayPath);
                if (string.IsNullOrEmpty(displayName))
                {
                    displayName = displayPath;
                }
                ButtonItem item = new ButtonItem()
                {
                    Text = "&" + (items.Count + 1) + ". " + displayName,
                    Tooltip = doc,
                    Tag = doc,
                };
                item.Click += new EventHandler(buttonItemRecentDocument_Click);
                items.Add(item);
            }
            galleryContainerRecent.SubItems.AddRange(items.ToArray());
        }

        void buttonItemRecentDocument_Click(object sender, EventArgs e)
        {
            ButtonItem btnItem = sender as ButtonItem;
            string document;
            if (btnItem == null || (document = btnItem.Tag as string) == null)
                return;
            string unityFolder;
            if (TryGetUnityRecentPath(document, out unityFolder))
            {
                Task.Run(() => openUnityFolder(unityFolder));
                return;
            }
            Task.Run(() => openWz(document));
        }

        /// <summary>最近使った項目に Unity アセットフォルダーを登録します（<c>unity:&lt;フォルダー&gt;</c> 形式）。</summary>
        private void AddRecentDocument(string document)
        {
            if (this.InvokeRequired)
            {
                try
                {
                    this.BeginInvoke(new Action(() => this.AddRecentDocument(document)));
                }
                catch (InvalidOperationException)
                {
                    // フォームが閉じている場合は何もしません。
                }
                return;
            }
            WcR2Config.Default.RecentDocuments.Remove(document);
            WcR2Config.Default.RecentDocuments.Insert(0, document);
            ConfigManager.Save();
            refreshRecentDocItems();
        }

        /// <summary>開けなくなった項目を最近使った項目から取り除きます。</summary>
        private void RemoveRecentDocument(string document)
        {
            if (this.InvokeRequired)
            {
                try
                {
                    this.BeginInvoke(new Action(() => this.RemoveRecentDocument(document)));
                }
                catch (InvalidOperationException)
                {
                }
                return;
            }
            if (WcR2Config.Default.RecentDocuments.Remove(document))
            {
                ConfigManager.Save();
                refreshRecentDocItems();
            }
        }

        private static bool TryGetUnityRecentPath(string document, out string folderPath)
        {
            folderPath = null;
            if (document == null
                || !document.StartsWith(UnityRecentPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string path = document.Substring(UnityRecentPrefix.Length);
            if (path.Length == 0)
            {
                return false;
            }
            folderPath = path;
            return true;
        }

        private static string NormalizeRecentPath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return path;
            }
            try
            {
                return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch (Exception)
            {
                return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
        }
        #endregion

        #region wzView和提取的事件和方法
        private void advTree1_DragEnter(object sender, DragEventArgs e)
        {
            string[] types = e.Data.GetFormats();
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                foreach (string file in files)
                {
                    if (Path.GetExtension(file) != ".wz")
                    {
                        e.Effect = DragDropEffects.None;
                        return;
                    }
                }
                e.Effect = DragDropEffects.Move;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void advTree1_DragDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                foreach (string file in files)
                {
                    Task.Run(() => openWz(file));
                }
            }
        }

        private void advTree1_AfterNodeSelect(object sender, AdvTreeNodeEventArgs e)
        {
            Wz_Node selectedNode = e.Node.AsWzNode();

            if (selectedNode == null)
            {
                return;
            }

            if (selectedNode.FullPathToFile.Contains("Language"))
            {
                this.advTree1.ContextMenuStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
                this.toolStripMenuItem5,
                this.tsmi1UpdateStringLinker});
            }
            else if (this.advTree1.ContextMenuStrip.Items.Contains(this.tsmi1UpdateStringLinker))
            {
                for (int i = 0; i < 2; i++)
                {
                    this.advTree1.ContextMenuStrip.Items.RemoveAt(this.advTree1.ContextMenuStrip.Items.Count - 1);
                }
            }

            if (selectedNode.FullPathToFile.Contains("Sound"))
            {
                this.advTree1.ContextMenuStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
                this.toolStripMenuItem5,
                this.tsmi1ExportSound});
            }
            else if (this.advTree1.ContextMenuStrip.Items.Contains(this.tsmi1ExportSound))
            {
                for (int i = 0; i < 2; i++)
                {
                    this.advTree1.ContextMenuStrip.Items.RemoveAt(this.advTree1.ContextMenuStrip.Items.Count - 1);
                }
            }

            listViewExWzDetail.BeginUpdate();
            listViewExWzDetail.Items.Clear();

            if (selectedNode.Value == null)
            {
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "ディレクトリ名", Path.GetFileName(e.Node.Text) }));
                autoResizeColumns(listViewExWzDetail);
            }
            else if (selectedNode.Value is Wz_File wzFile)
            {
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "ファイル名", wzFile.Header.FileName }));
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "ファイルサイズ", wzFile.Header.FileSize + " バイト" }));
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "著作権", wzFile.Header.Copyright }));
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "バージョン", wzFile.GetMergedVersion().ToString() }));
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "WZタイプ", wzFile.IsSubDir ? "Subdirectory" : wzFile.Type.ToString() }));

                foreach (Wz_File subFile in wzFile.MergedWzFiles)
                {
                    listViewExWzDetail.Items.Add(" ");
                    listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "ファイル名", subFile.Header.FileName }));
                    listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "ファイルサイズ", subFile.Header.FileSize + " バイト" }));
                    listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "著作権", subFile.Header.Copyright }));
                    listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "バージョン", subFile.Header.WzVersion.ToString() }));
                }

                autoResizeColumns(listViewExWzDetail);
            }
            else if (selectedNode.Value is UnityAssetImage unityImage)
            {
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "IMG名", unityImage.Name }));
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] {
                    "WZタイプ", ClassicWzTypeMap.GetWzTypeOrBase(unityImage.Name).ToString() }));
                autoResizeColumns(listViewExWzDetail);

                advTree2.ClearAndDisposeAllNodes();

                QueryPerformance.Start();
                try
                {
                    // 内容（WZJS ツリー／サウンド一覧）は初回選択時に構築し、UnityAssetImage が結果を保持します。
                    // 上位ノードチェーンを補い、プラグイン（アバター等）が WZ と同じ型判定・パス判定を使えるようにします。
                    Node imageNode = createNode(unityImage.GetRootedNode());
                    advTree2.Nodes.Add(imageNode);
                    imageNode.Expand();
                    QueryPerformance.End();
                    double ms = (Math.Round(QueryPerformance.GetLastInterval(), 4) * 1000);

                    labelItemStatus.Text = "インポート済み。時間が経過した：" + ms + "ミリ秒";
                }
                catch (Exception ex)
                {
                    labelItemStatus.Text = "インポートに失敗しました：" + ex.Message;
                }
            }
            else if (selectedNode.Value is Wz_Image wzImage)
            {
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "IMG名", wzImage.Name }));
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "IMGサイズ", wzImage.Size + " バイト" }));
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "IMGオフセット", wzImage.Offset + " バイト" }));
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "パス", wzImage.Node.FullPathToFile }));
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "チェックサム", wzImage.Checksum.ToString() }));
                autoResizeColumns(listViewExWzDetail);

                advTree2.ClearAndDisposeAllNodes();
                //advTree2.Nodes.Clear();

                QueryPerformance.Start();
                try
                {
                    Exception ex;
                    if (wzImage.TryExtract(out ex))
                    {
                        advTree2.Nodes.Add(createNode(wzImage.Node));
                        advTree2.Nodes[0].Expand();
                        QueryPerformance.End();
                        double ms = (Math.Round(QueryPerformance.GetLastInterval(), 4) * 1000);

                        labelItemStatus.Text = "インポート済み。時間が経過した：" + ms + "ミリ秒";
                    }
                    else
                    {

                        labelItemStatus.Text = "インポートに失敗しました：" + ex.Message;
                    }
                }
                catch (Exception ex)
                {
                    labelItemStatus.Text = "インポートに失敗しました：" + ex.Message;
                }
            }
            else if (selectedNode.Value is UnityJsonAsset jsonAsset)
            {
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] { "JSON名", jsonAsset.Name }));
                listViewExWzDetail.Items.Add(new ListViewItem(new string[] {
                    "WZタイプ", ClassicWzTypeMap.GetWzTypeOrBase(jsonAsset.ImageKey).ToString() }));
                autoResizeColumns(listViewExWzDetail);

                advTree2.ClearAndDisposeAllNodes();

                QueryPerformance.Start();
                try
                {
                    // JSON 於第一次選取時才解析，UnityJsonAsset 會保留結果。
                    // 上位ノードチェーンを補い、プラグインが WZ と同じ型判定・パス判定を使えるようにします。
                    Node jsonNode = createNode(jsonAsset.GetRootedNode());
                    advTree2.Nodes.Add(jsonNode);
                    jsonNode.Expand();
                    QueryPerformance.End();
                    double ms = (Math.Round(QueryPerformance.GetLastInterval(), 4) * 1000);

                    labelItemStatus.Text = "インポート済み。時間が経過した：" + ms + "ミリ秒";
                }
                catch (Exception ex)
                {
                    labelItemStatus.Text = "インポートに失敗しました：" + ex.Message;
                }
            }
            listViewExWzDetail.EndUpdate();
        }

        private void autoResizeColumns(ListViewEx listView)
        {
            listView.AutoResizeColumns(ColumnHeaderAutoResizeStyle.ColumnContent);
            foreach (System.Windows.Forms.ColumnHeader column in listView.Columns)
            {
                column.Width += (int)(listView.Font.Size * 2);
            }
        }

        private void advTree2_NodeDoubleClick(object sender, TreeNodeMouseEventArgs e)
        {
            if (e.Node == null || e.Button != MouseButtons.Left)
                return;
            this.ShowNodeDetail(e.Node);
        }

        /// <summary>
        /// 指定ノードを 3 番目のツリービュー（ノード詳細）に展開表示します。
        /// advTree2 のダブルクリックと、DB2 などからのノード選択で共用します。
        /// </summary>
        private void ShowNodeDetail(Node parentNode)
        {
            historyNodeList.Clear();
            advTree3.Nodes.Clear();

            if (parentNode == null || parentNode.AsWzNode() == null)
            {
                return;
            }

            advTree3.BeginUpdate();
            try
            {
                var node = createNodeDetail(parentNode);
                node.ExpandAll();
                advTree3.Nodes.Add(node);
                advTree3.SelectedNode = node;
            }
            finally
            {
                advTree3.EndUpdate();
            }
        }

        private Node createNodeDetail(Node parentNode)
        {
            Node newNode = new Node(parentNode.Text);
            newNode.Tag = parentNode.Tag;
            Wz_Node wzNode = newNode.AsWzNode();
            if (wzNode != null)
            {
                newNode.Cells.Add(new Cell(wzNode.Value == null ? "<" + parentNode.Nodes.Count + ">" : getValueString(wzNode.Value)));
                newNode.Cells.Add(new Cell(wzNode.Value == null ? null : wzNode.Value.GetType().Name));
                newNode.ImageKey = wzNode.Value == null ? "dir" : (getValueImageKey(wzNode.Value) ?? "num");
            }
            foreach (Node subNode in parentNode.Nodes)
            {
                newNode.Nodes.Add(createNodeDetail(subNode));
            }
            return newNode;
        }

        private string getValueString(object value)
        {
            switch (value)
            {
                case UnityCanvas unityCanvas:
                    return "canvas " + unityCanvas.Path;

                case Wz_Png png:
                    return $"png {png.Width}*{png.Height} ({(int)png.Format}{(png.Scale > 0 ? $", {png.Scale}" : null)})";

                case byte[] pngData:
                    return $"png {pngData.Length} バイト";

                case UnityJsonAsset jsonAsset:
                    return "json " + jsonAsset.ImageKey;

                case UnityWzImage unityImage:
                    return $"unity img {unityImage.Name}";

                case Wz_Vector vector:
                    return $"({vector.X}, {vector.Y})";

                case Wz_Uol uol:
                    return uol.Uol;

                case Wz_Sound sound:
                    return $"sound {sound.Ms}ms";

                case Wz_Image img:
                    return $"<{img.Node.Nodes.Count}>";

                case Wz_RawData rawData:
                    return $"rawdata {rawData.Length}";

                case Wz_Convex convex:
                    return $"convex [{convex.Points.Length}]";

                case Wz_Video video:
                    return $"video {video.Length}";

                default:
                    string cellVal = Convert.ToString(value);
                    if (cellVal != null && cellVal.Length > 50)
                    {
                        cellVal = cellVal.Substring(0, 50);
                    }
                    return cellVal;
            }
        }

        private string getValueImageKey(object value)
        {
            return value switch
            {
                string => "str",
                short or int or long or float or double=> "num",
                UnityCanvas => "png",
                UnityWzImage => "img",
                Wz_Png => "png",
                byte[] => "png",
                Wz_Vector => "vector",
                Wz_Uol => "uol",
                Wz_Sound sound => sound.SoundType == Wz_SoundType.Binary ? "rawdata" : "mp3",
                Wz_Image => "img",
                Wz_RawData => "rawdata",
                Wz_Convex => "convex",
                Wz_Video => "video",
                _ => null
            };
        }

        private void advTree3_AfterNodeSelect(object sender, AdvTreeNodeEventArgs e)
        {
            if (e.Node == null)
                return;

            if (!historySelecting && (historyNodeList.Count == 0 || e.Node != historyNodeList.Current))
            {
                historyNodeList.Add(e.Node);
            }
            else
            {
                historySelecting = false;
            }

            Wz_Node selectedNode = e.Node.AsWzNode();
            if (selectedNode == null)
                return;

            switch (selectedNode.Value)
            {
                case UnityCanvas unityCanvas:
                    try
                    {
                        byte[] canvasPng = unityCanvas.GetPng();
                        if (canvasPng != null)
                        {
                            unityCanvas.EnsureExternalPngInfo();
                            pictureBoxEx1.PictureName = GetSelectedNodeImageName();
                            // Wz_Png として表示する: 保存時に元の PNG をそのまま書き出せるようにするため。
                            pictureBoxEx1.ShowImage(unityCanvas);
                            this.cmbItemAniNames.Items.Clear();
                            if (this.pictureBoxEx1.IsPaused)
                            {
                                ResumePictureBox();
                            }
                            advTree3.PathSeparator = ".";
                            textBoxX1.Text = "データ長:  " + canvasPng.Length + " バイト\r\n" +
                                "サイズ:  " + unityCanvas.Width + "*" + unityCanvas.Height + "\r\n" +
                                "パス:  " + unityCanvas.Path;
                        }
                        else
                        {
                            textBoxX1.Text = "画像が見つかりません。";
                        }
                    }
                    catch (Exception ex)
                    {
                        textBoxX1.Text = "画像を読み込めませんでした：" + ex.Message;
                    }
                    break;

                case Wz_Png png:
                    pictureBoxEx1.PictureName = GetSelectedNodeImageName();
                    pictureBoxEx1.ShowImage(png);
                    this.cmbItemAniNames.Items.Clear();
                    if (this.pictureBoxEx1.IsPaused)
                    {
                        ResumePictureBox();
                    }
                    if (png.ActualPages > 1)
                    {
                        for (int i = 0; i < png.ActualPages; i++)
                            this.cmbItemAniNames.Items.Add(i);
                    }

                    advTree3.PathSeparator = ".";
                    textBoxX1.Text = "データ長:  " + png.DataLength + " バイト\r\n" +
                        "オフセット:  " + png.Offset + "\r\n" +
                        "サイズ:  " + png.Width + "*" + png.Height + "\r\n" +
                        "PNG形式:  " + png.Format + "(" + (int)png.Format + ")\r\n" +
                        "スケール: " + png.Scale + "(x" + png.ActualScale + ")\r\n" +
                        "ページ: " + png.Pages + "(" + png.ActualPages + ")\r\n" +
                        "不明1: " + png.Unknown1;

                    var sourceNode = selectedNode.GetLinkedSourceNode(PluginManager.FindWz);
                    if (sourceNode != selectedNode)
                    {
                        png = sourceNode.GetValueEx<Wz_Png>(null);
                        if (png != null)
                        {
                            string linkStr = Convert.ToString((selectedNode.Nodes["source"] ?? selectedNode.Nodes["_inlink"] ?? selectedNode.Nodes["_outlink"])?.Value);
                            if (linkStr != null && linkStr.Contains("\n") && !linkStr.Contains("\r\n"))
                            {
                                linkStr = linkStr.Replace("\n", "\r\n");
                            }
                            textBoxX1.AppendText("\r\n\r\n" + Convert.ToString(linkStr));

                            pictureBoxEx1.PictureName = GetSelectedNodeImageName();
                            pictureBoxEx1.ShowImage(png);
                            this.cmbItemAniNames.Items.Clear();
                            advTree3.PathSeparator = ".";
                            textBoxX1.AppendText("\r\n\r\nデータ長:  " + png.DataLength + " バイト\r\n" +
                                "オフセット:  " + png.Offset + "\r\n" +
                                "サイズ:  " + png.Width + "*" + png.Height + "\r\n" +
                                "PNG形式:  " + png.Format + "(" + (int)png.Format + ")\r\n" +
                                "スケール: " + png.Scale + "(x" + png.ActualScale + ")\r\n" +
                                "ページ: " + png.Pages + "(" + png.ActualPages + ")\r\n" +
                                "不明1: " + png.Unknown1);
                        }
                    }
                    break;

                case byte[] pngData:
                    try
                    {
                        pictureBoxEx1.PictureName = GetSelectedNodeImageName();
                        pictureBoxEx1.ShowImage(pngData);
                        this.cmbItemAniNames.Items.Clear();
                        if (this.pictureBoxEx1.IsPaused)
                        {
                            ResumePictureBox();
                        }
                        advTree3.PathSeparator = ".";
                        textBoxX1.Text = "データ長:  " + pngData.Length + " バイト";
                    }
                    catch (Exception)
                    {
                        textBoxX1.Text = "画像を読み込めませんでした。";
                    }
                    break;

                case Wz_Vector vector:
                    textBoxX1.Text = "x: " + vector.X + " px\r\n" +
                        "y: " + vector.Y + " px";
                    break;

                case Wz_Convex convex:
                    var sb = new StringBuilder();
                    for (int i = 0; i < convex.Points.Length; i++)
                    {
                        if (i > 0) sb.AppendLine();
                        sb.AppendFormat("({0}, {1})", convex.Points[i].X, convex.Points[i].Y);
                    }
                    textBoxX1.Text = sb.ToString();
                    break;

                case Wz_Uol uol:
                    textBoxX1.Text = "uolPath: " + uol.Uol;
                    break;

                case Wz_Sound sound:
                    preLoadSound(sound, selectedNode.Text);
                    textBoxX1.Text = "データ長:  " + sound.DataLength + " バイト\r\n" +
                        "オフセット:  " + sound.Offset + "\r\n" +
                        "長さ: " + sound.Ms + " ms\r\n" +
                        "チャンネル: " + sound.Channels + "\r\n" +
                        "周波数: " + sound.Frequency + " Hz\r\n" +
                        "タイプ: " + sound.SoundType.ToString();
                    break;

                case Wz_Image:
                    //do nothing;
                    break;

                case Wz_RawData rawData:
                    textBoxX1.Text = "データ長:  " + rawData.Length + " バイト\r\n" +
                        "オフセット:  " + rawData.Offset;
                    break;

                case Wz_Video video:
                    textBoxX1.Text = "データ長:  " + video.Length + " バイト\r\n" +
                        "オフセット:  " + video.Offset;
                    if (this.pictureBoxEx1.ShowOverlayAni) break; // 애니메이션 중첩 중일때는 자동 video 미리보기 없음
                    var origin = selectedNode.FindNodeByPath("origin").GetValueEx<Wz_Vector>(null);
                    var videoFrameData = this.pictureBoxEx1.LoadVideo(video, origin);
                    pictureBoxEx1.PictureName = GetSelectedNodeImageName();
                    this.pictureBoxEx1.ShowAnimation(videoFrameData);
                    this.cmbItemAniNames.Items.Clear();
                    if (this.pictureBoxEx1.IsPaused)
                    {
                        ResumePictureBox();
                    }
                    break;


                default:
                    string valueStr = Convert.ToString(selectedNode.Value);
                    if (valueStr != null && valueStr.Contains("\n") && !valueStr.Contains("\r\n"))
                    {
                        valueStr = valueStr.Replace("\n", "\r\n");
                    }
                    textBoxX1.Text = Convert.ToString(valueStr);

                    switch (selectedNode.Text)
                    {
                        case "source":
                        case "_inlink":
                        case "_outlink":
                            {
                                var parentNode = selectedNode.ParentNode;
                                if (parentNode != null && parentNode.Value is Wz_Png)
                                {
                                    var linkNode = parentNode.GetLinkedSourceNode(PluginManager.FindWz);
                                    var png = linkNode.GetValueEx<Wz_Png>(null);

                                    if (png != null)
                                    {
                                        pictureBoxEx1.PictureName = GetSelectedNodeImageName();
                                        pictureBoxEx1.ShowImage(png);
                                        this.cmbItemAniNames.Items.Clear();
                                        advTree3.PathSeparator = ".";
                                        textBoxX1.AppendText("\r\n\r\nデータ長:  " + png.DataLength + " バイト\r\n" +
                                            "オフセット:  " + png.Offset + "\r\n" +
                                            "サイズ:  " + png.Width + "*" + png.Height + "\r\n" +
                                            "PNG形式:  " + png.Format + "(" + (int)png.Format + ")\r\n" +
                                            "スケール: " + png.Scale + "(x" + png.ActualScale + ")\r\n" +
                                            "ページ: " + png.Pages + "(" + png.ActualPages + ")");
                                    }
                                }
                            }
                            break;
                    }
                    break;
            }
        }

        private void pictureBox1_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            /*
            if (pictureBox1.Image != null && e.Button == MouseButtons.Left)
            {
                string tempFile = Path.Combine(Path.GetTempPath(), Convert.ToString(pictureBox1.Tag));
                switch (Path.GetExtension(tempFile))
                {
                    case ".png":
                        pictureBox1.Image.Save(tempFile, System.Drawing.Imaging.ImageFormat.Png);
                        System.Diagnostics.Process.Start(tempFile);
                        break;
                    case ".gif":
                        pictureBox1.Image.Save(tempFile, System.Drawing.Imaging.ImageFormat.Gif);
                        System.Diagnostics.Process.Start(tempFile);
                        break;
                    default:
                        MessageBoxEx.Show("不识别的文件名：" + tempFile, "喵~");
                        break;
                }
            }*/
        }

        private void listViewExString_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                this.listViewExStringFind();
            }
        }

        private void listViewExString_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                this.listViewExStringFind();
            }
            else if (e.KeyCode == Keys.C && e.Control)
            {
                this.listViewExStringCopy();
            }
        }

        private void listViewExStringFind()
        {
            if (listViewExString.SelectedItems.Count == 0 || advTree1.Nodes.Count == 0)
            {
                return;
            }
            string id = listViewExString.SelectedItems[0].Text;
            string nodePath = listViewExString.SelectedItems[0].SubItems[3].Text;
            List<string[]> objPathList = detectObjPathByStringPath(id, nodePath);

            //分离wz路径和img路径
            foreach (string[] fullPath in objPathList)
            {
                //寻找所有可能的wzfile
                List<Wz_Node> allWzFile = new List<Wz_Node>();
                Wz_Type wzType = ParseType(fullPath[0]);
                foreach (var wzs in this.openedWz)
                {
                    foreach (var wzf in wzs.wz_files)
                    {
                        if (wzf.Type == wzType && wzf.OwnerWzFile == null)
                        {
                            allWzFile.Add(wzf.Node);
                        }
                    }
                }

                //开始搜索
                foreach (var wzFileNode in allWzFile)
                {
                    Wz_Node node = SearchNode(wzFileNode, fullPath, 1);
                    if (node != null)
                    {
                        OnSelectedWzNode(node); //遇到第一个 选中 返回
                        return;
                    }
                }
            }

            //失败
            if (this.TryFindUnityStringNode(id, nodePath))
            {
                return;
            }

            string path;
            if (objPathList.Count == 1)
            {
                path = string.Join("\\", objPathList[0]);
            }
            else
            {
                path = "(" + objPathList.Count + ") ノード";
            }
            labelItemStatus.Text = "ノードが見つかりませんでした: " + path;
        }

        private Wz_Node SearchNode(Wz_Node parent, string[] path, int startIndex)
        {
            if (startIndex >= path.Length)
            {
                return null;
            }
            if (parent.Value is Wz_Image)
            {
                Wz_Image img = parent.GetValue<Wz_Image>();
                if (!img.TryExtract())
                {
                    return null;
                }
                parent = img.Node;
            }
            string nodeName = path[startIndex];
            if (!string.IsNullOrEmpty(nodeName))
            {
                Wz_Node child = parent.FindNodeByPath(false, true, nodeName);
                if (child != null)
                {
                    return (startIndex == path.Length - 1) ? child : SearchNode(child, path, startIndex + 1);
                }
            }
            else //遍历全部
            {
                foreach (Wz_Node child in parent.Nodes)
                {
                    if (child.Nodes.Count == 0) //只过滤文件夹 未来有需求再改
                    {
                        continue;
                    }
                    Wz_Node find = SearchNode(child, path, startIndex + 1);
                    if (find != null)
                    {
                        return (startIndex == path.Length - 1) ? null : find;
                    }

                }
            }

            return null;
        }

        /// <summary>文字列結果の分類。Unity アセットのノード名には <c>.img</c> 拡張子がありません。</summary>
        private enum UnityStringCategory
        {
            None,
            Item,
            Equip,
            Mob,
            Npc,
            Skill,
            Map,
            Quest,
        }

        /// <summary>
        /// 文字列検索結果から Unity データセット内の対応ノードを探します: まず img を選択し（advTree1）、
        /// 続いて img 内のノードを選択します（advTree2）。
        /// </summary>
        private bool TryFindUnityStringNode(string id, string stringNodePath)
        {
            if (this.openedUnitySources == null || this.openedUnitySources.Count == 0)
            {
                return false;
            }

            int entryId;
            if (!int.TryParse(id, out entryId))
            {
                return false;
            }

            UnityStringCategory category = GetUnityStringCategory(stringNodePath);
            string rootDirectory = GetUnityStringRootDirectory(category);
            if (rootDirectory == null)
            {
                return false;
            }

            foreach (UnityAssetDocument document in this.openedUnitySources.Values)
            {
                ClassicCatalog catalog = document.Source.Catalog;
                foreach (string candidate in GetUnityStringPathCandidates(catalog, category, entryId))
                {
                    if (this.SelectUnityNode(document, candidate))
                    {
                        return true;
                    }
                }

                // 保険: WZ の分類ディレクトリやゼロ埋め方法はアセットツリーと異なる場合があるため、id の数値で分類ディレクトリを走査します。
                string imageKey = catalog.FindImageKeyByNumericName(rootDirectory, entryId);
                if (imageKey != null && this.SelectUnityNode(document, imageKey))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 文字列ノードのパス（例: <c>Eqp.img\100\0\01002000</c>）で分類を判定します。
        /// Unity の文字列テーブルのノード名は <c>.img</c> 付き、アセットツリーはなしですが、どちらの書き方も受け付けます。
        /// </summary>
        private static UnityStringCategory GetUnityStringCategory(string stringNodePath)
        {
            if (string.IsNullOrEmpty(stringNodePath))
            {
                return UnityStringCategory.None;
            }
            int arrow = stringNodePath.IndexOf(" -> ", StringComparison.Ordinal);
            if (arrow >= 0)
            {
                stringNodePath = stringNodePath.Substring(0, arrow);
            }
            foreach (string segment in stringNodePath.Split('\\'))
            {
                string name = segment;
                if (name.EndsWith(".img", StringComparison.OrdinalIgnoreCase))
                {
                    name = name.Substring(0, name.Length - 4);
                }
                switch (name.ToLowerInvariant())
                {
                    case "eqp":
                        return UnityStringCategory.Equip;
                    case "item":
                    case "consume":
                    case "install":
                    case "ins":
                    case "etc":
                    case "pet":
                    case "cash":
                        return UnityStringCategory.Item;
                    case "mob":
                        return UnityStringCategory.Mob;
                    case "npc":
                        return UnityStringCategory.Npc;
                    case "skill":
                        return UnityStringCategory.Skill;
                    case "map":
                        return UnityStringCategory.Map;
                    case "quest":
                    case "questdata":
                    case "questinfo":
                        return UnityStringCategory.Quest;
                }
            }
            return UnityStringCategory.None;
        }

        private static string GetUnityStringRootDirectory(UnityStringCategory category)
        {
            switch (category)
            {
                case UnityStringCategory.Item:
                    return "Item";
                case UnityStringCategory.Equip:
                    return "Character";
                case UnityStringCategory.Mob:
                    return "Mob";
                case UnityStringCategory.Npc:
                    return "Npc";
                case UnityStringCategory.Skill:
                    return "Skill";
                case UnityStringCategory.Map:
                    return "Map";
                case UnityStringCategory.Quest:
                    return "Quest";
                default:
                    return null;
            }
        }

        private static List<string> GetUnityStringPathCandidates(
            ClassicCatalog catalog, UnityStringCategory category, int id)
        {
            switch (category)
            {
                case UnityStringCategory.Item:
                    return catalog.GetItemPathCandidates(id);
                case UnityStringCategory.Equip:
                    return catalog.GetEquipPathCandidates(id);
                case UnityStringCategory.Mob:
                    return catalog.GetMobPathCandidates(id);
                case UnityStringCategory.Npc:
                    return catalog.GetNpcPathCandidates(id);
                case UnityStringCategory.Skill:
                    return catalog.GetSkillPathCandidates(id);
                case UnityStringCategory.Map:
                    return catalog.GetMapPathCandidates(id);
                case UnityStringCategory.Quest:
                    return catalog.GetQuestPathCandidates(id);
                default:
                    return new List<string>();
            }
        }

        /// <summary>Unity データセット内のパスを選択します: まず advTree1 で img を選び、次に advTree2 でその中のノードを選びます。</summary>
        private bool SelectUnityNode(UnityAssetDocument document, string nodePath)
        {
            string imageKey, innerPath;
            if (!document.Source.Catalog.TrySplitImagePrefix(nodePath, out imageKey, out innerPath))
            {
                return false;
            }

            Node imageTreeNode = findUnityTreeNode(document.TreeNode, imageKey.Split('/'));
            if (imageTreeNode == null)
            {
                return false;
            }

            advTree1.SelectedNode = imageTreeNode;
            imageTreeNode.EnsureVisible();
            if (advTree2.Nodes.Count == 0)
            {
                return false;
            }

            Node targetNode = string.IsNullOrEmpty(innerPath)
                ? advTree2.Nodes[0]
                : findUnityTreeNode(advTree2.Nodes[0], innerPath.Split('/'));
            if (targetNode == null)
            {
                return false;
            }

            targetNode.EnsureVisible();
            advTree2.SelectedNode = targetNode;
            this.ShowNodeDetail(targetNode);
            return true;
        }

        /// <summary>
        /// ノードを生成した Unity データセットを返します（上位チェーンを辿って img から判定）。
        /// </summary>
        private static ClassicWzSource GetUnityNodeSource(Wz_Node node)
        {
            for (Wz_Node current = node; current != null; current = current.ParentNode)
            {
                if (current.GetValue<Wz_Image>() is UnityAssetImage image)
                {
                    return image.Source;
                }
            }
            return null;
        }

        private static Node findUnityTreeNode(Node parent, string[] segments)
        {
            Node node = parent;
            foreach (string segment in segments)
            {
                if (segment.Length == 0)
                {
                    continue;
                }
                Node next = null;
                long segmentNumber;
                bool segmentIsNumber = long.TryParse(segment, out segmentNumber);
                foreach (Node child in node.Nodes)
                {
                    if (string.Equals(child.Text, segment, StringComparison.OrdinalIgnoreCase))
                    {
                        next = child;
                        break;
                    }
                }
                if (next == null)
                {
                    // img ノードは .img 付きで、パスの側は .img 無しの場合があります（例: 01002000 / 01002000.img）。
                    foreach (Node child in node.Nodes)
                    {
                        if (string.Equals(StripImgSuffix(child.Text), StripImgSuffix(segment), StringComparison.OrdinalIgnoreCase))
                        {
                            next = child;
                            break;
                        }
                        // id ノードのゼロ埋め桁数が異なる場合があります（02000000 / 2000000）。
                        long childNumber;
                        if (segmentIsNumber && long.TryParse(StripImgSuffix(child.Text), out childNumber)
                            && childNumber == segmentNumber)
                        {
                            next = child;
                        }
                    }
                }
                if (next == null)
                {
                    return null;
                }
                node = next;
            }
            return node;
        }

        private static string StripImgSuffix(string name)
        {
            return name != null && name.EndsWith(".img", StringComparison.OrdinalIgnoreCase)
                ? name.Substring(0, name.Length - 4)
                : name;
        }

        private bool OnSelectedWzNode(Wz_Node wzNode)
        {
            Wz_File wzFile = wzNode.GetNodeWzFile();
            if (wzFile == null)
            {
                // Unity データセットのノードは Wz_File を持たないため、アセットツリーを辿って選択します。
                return this.SelectUnityWzNode(wzNode);
            }

            string[] path = wzNode.FullPathToFile.Split('\\');
            Node treeNode = findWzFileTreeNode(wzFile);
            if (treeNode == null)
            {
                return false;
            }

            for (int i = 1; i < path.Length; i++)
            {
                Node find = null;
                foreach (Node child in treeNode.Nodes)
                {
                    if (child.Text == path[i])
                    {
                        find = child;
                        break;
                    }
                }
                if (find == null)
                {
                    return false;
                }

                if (find.AsWzNode()?.Value is Wz_Image)
                {
                    advTree1.SelectedNode = find;
                    if (advTree2.Nodes.Count > 0)
                    {
                        treeNode = advTree2.Nodes[0];
                    }
                    else
                    {
                        return false;
                    }
                }
                else
                {
                    treeNode = find;
                }
            }

            treeNode.EnsureVisible();
            advTree2.SelectedNode = treeNode;
            this.ShowNodeDetail(treeNode);
            return true;
        }

        /// <summary>
        /// Unity データセットのノードを選択します。img 相当のノードを advTree1 で選び、
        /// 残りのパスを advTree2 で辿ってから 3 番目のツリービューを展開します。
        /// </summary>
        private bool SelectUnityWzNode(Wz_Node wzNode)
        {
            if (this.openedUnitySources == null || this.openedUnitySources.Count == 0)
            {
                return false;
            }

            string[] segments = wzNode.FullPathToFile.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0)
            {
                return false;
            }

            // 複数の Unity クライアントを開いている場合に備え、このノードを生成したデータセットを優先します。
            ClassicWzSource ownerSource = GetUnityNodeSource(wzNode);
            List<UnityAssetDocument> documents = this.openedUnitySources.Values.ToList();
            if (ownerSource != null)
            {
                documents = documents.OrderBy(d => ReferenceEquals(d.Source, ownerSource) ? 0 : 1).ToList();
            }

            // まずカタログキー形式（Item/Consume/0200/02000000/info/icon）で選択を試します。
            string catalogPath = string.Join("/", segments.Select(StripImgSuffix));
            foreach (UnityAssetDocument document in documents)
            {
                if (this.SelectUnityNode(document, catalogPath))
                {
                    return true;
                }
            }

            // カタログに無いパス（合成ディレクトリなど）は .img ノードを直接辿ります。
            int imageIndex = segments.Length - 1;
            while (imageIndex > 0 && !segments[imageIndex].EndsWith(".img", StringComparison.OrdinalIgnoreCase))
            {
                imageIndex--;
            }
            if (imageIndex < 0 || !segments[imageIndex].EndsWith(".img", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            Node imageTreeNode = null;
            foreach (UnityAssetDocument document in documents)
            {
                // コンテンツツリーのルート名（データセット名など）は環境によって異なるため、
                // 先頭セグメントを落としながら一致を試します。
                for (int start = 0; start <= imageIndex && imageTreeNode == null; start++)
                {
                    string[] imageSegments = new string[imageIndex + 1 - start];
                    Array.Copy(segments, start, imageSegments, 0, imageSegments.Length);
                    imageTreeNode = findUnityTreeNode(document.TreeNode, imageSegments);
                }
                if (imageTreeNode != null)
                {
                    break;
                }
            }
            if (imageTreeNode == null)
            {
                return false;
            }

            advTree1.SelectedNode = imageTreeNode;
            imageTreeNode.EnsureVisible();
            if (advTree2.Nodes.Count == 0)
            {
                return false;
            }

            Node targetNode = advTree2.Nodes[0];
            if (imageIndex + 1 < segments.Length)
            {
                string[] innerSegments = new string[segments.Length - imageIndex - 1];
                Array.Copy(segments, imageIndex + 1, innerSegments, 0, innerSegments.Length);
                targetNode = findUnityTreeNode(targetNode, innerSegments);
                if (targetNode == null)
                {
                    return false;
                }
            }

            targetNode.EnsureVisible();
            advTree2.SelectedNode = targetNode;
            this.ShowNodeDetail(targetNode);
            return true;
        }

        private void listViewExStringCopy()
        {
            if (listViewExString.SelectedItems.Count == 0 || advTree1.Nodes.Count == 0)
            {
                return;
            }

            StringBuilder sb = new StringBuilder();
            foreach (ListViewItem.ListViewSubItem item in listViewExString.SelectedItems[0].SubItems)
            {
                sb.Append(item.Text).Append(" ");
            }
            sb.Remove(sb.Length - 1, 1);
            Clipboard.SetText(sb.ToString(), TextDataFormat.UnicodeText);
            labelItemStatus.Text = "クリップボードにコピーされました。";
        }

        private List<string[]> detectObjPathByStringPath(string id, string stringNodePath)
        {
            List<string[]> pathList = new List<string[]>();

            List<string> wzPath = new List<string>();
            List<string> imagePath = new List<string>();

            Action addPath = () =>
            {
                List<string> fullPath = new List<string>(wzPath.Count + imagePath.Count);
                fullPath.AddRange(wzPath);
                fullPath.AddRange(imagePath);
                pathList.Add(fullPath.ToArray());
            };

            string[] pathArray = stringNodePath.Split('\\');
            switch (pathArray[0])
            {
                case "Cash.img":
                case "Consume.img":
                case "Etc.img":
                case "Pet.img":
                    wzPath.Add("Item");
                    wzPath.Add(pathArray[0].Substring(0, pathArray[0].IndexOf(".img")));
                    if (pathArray[0] == "Pet.img")
                    {
                        wzPath.Add(id.TrimStart('0') + ".img");
                    }
                    else
                    {
                        id = id.PadLeft(8, '0');
                        wzPath.Add(id.Substring(0, 4) + ".img");
                        imagePath.Add(id);
                    }
                    addPath();
                    break;

                case "Ins.img": //KMST1066
                    wzPath.Add("Item");
                    wzPath.Add("Install");
                    wzPath.Add("");
                    id = id.PadLeft(8, '0');
                    imagePath.Add(id);
                    for (int len = 4; len <= 6; len++)
                    {
                        wzPath[2] = id.Substring(0, len) + ".img";
                        addPath();
                    }
                    break;

                case "Eqp.img":
                    wzPath.Add("Character");
                    if (pathArray[2] == "Taming")
                    {
                        wzPath.Add("TamingMob");
                    }
                    else if (pathArray[2] != "Skin")
                    {
                        wzPath.Add(pathArray[2]);
                    }
                    wzPath.Add(id.PadLeft(8, '0') + ".img");
                    addPath();
                    //往往这个不靠谱。。 加一个任意门备用
                    wzPath[1] = "";
                    addPath();
                    break;

                case "GuildCastle.img":
                    wzPath.AddRange(new string[] { "Etc", "GuildCastle.img", "ResearchList", pathArray[2], id } );
                    addPath();
                    break;

                case "Map.img":
                    id = id.PadLeft(9, '0');
                    wzPath.AddRange(new string[] { "Map", "Map", "Map" + id[0], id + ".img" });
                    addPath();
                    break;

                case "Mob.img":
                    wzPath.Add("Mob");
                    wzPath.Add(id.PadLeft(7, '0') + ".img");
                    addPath();
                    //Add special mobs
                    foreach (var i in new string[] { "AbyssExpeditionMob", "MExplorerMob", "QuestCountGroup", "RoguelikeMob" })
                    {
                        wzPath.Clear();
                        wzPath.AddRange(new string[] { "Mob", i, id.PadLeft(7, '0') + ".img" });
                        addPath();
                    }
                    //Redmoon
                    wzPath.Clear();
                    wzPath.AddRange(new string[] { "Mob", "RoguelikeMob", "Redmoon", id.PadLeft(7, '0') + ".img" });
                    addPath();
                    break;

                case "Npc.img":
                    wzPath.Add("Npc");
                    wzPath.Add(id.PadLeft(7, '0') + ".img");
                    addPath();
                    break;

                case "Roguelike.img":
                case "Redmoon.img":
                    switch (pathArray[1])
                    {
                        case "artifact":
                            wzPath.Add("Item");
                            wzPath.Add("Consume");
                            id = id.PadLeft(8, '0');
                            wzPath.Add(id.Substring(0, 4) + ".img");
                            imagePath.Add(id);
                            addPath();
                            break;
                        case "skill":
                            foreach (var i in new string[] { "Skill", "Buff" })
                            {
                                wzPath.Clear();
                                wzPath.AddRange(new string[] { "Skill", "Roguelike", i, id + ".img" });
                                addPath();
                                wzPath.Clear();
                                wzPath.AddRange(new string[] { "Skill", "Roguelike", i, "Redmoon", id + ".img" });
                                addPath();
                            }
                            break;
                    }
                    break;

                case "Skill.img":
                    id = id.PadLeft(7, '0');
                    wzPath.Add("Skill");
                    //old skill
                    wzPath.Add(id.Substring(0, id.Length - 4) + ".img");
                    imagePath.Add("skill");
                    imagePath.Add(id);
                    addPath();
                    if (Regex.IsMatch(id, @"80\d{6}")) //kmst new skill
                    {
                        wzPath[1] = id.Substring(0, 6) + ".img";
                        addPath();
                    }
                    break;

                case "0910.img":
                    wzPath.Add("Item");
                    wzPath.Add("Special");
                    wzPath.Add("0910.img");
                    imagePath.Add(id);
                    addPath();
                    break;

                case "SetItemInfo.img":
                    wzPath.Add("Etc");
                    wzPath.Add("SetItemInfo.img");
                    imagePath.Add(id);
                    addPath();
                    break;

                case "QuestData":
                    wzPath.Add("Quest");
                    wzPath.Add("QuestData");
                    wzPath.Add($"{id}.img");
                    addPath();
                    break;

                case "QuestInfo.img":
                    wzPath.Add("Quest");
                    wzPath.Add("QuestInfo.img");
                    wzPath.Add($"{id}");
                    addPath();
                    break;

                case "AchievementData":
                    wzPath.Add("Etc");
                    wzPath.Add("Achievement");
                    wzPath.Add("AchievementData");
                    wzPath.Add($"{id}.img");
                    addPath();
                    break;

                default:
                    break;
            }

            return pathList;
        }

        /// <summary>
        /// 通过给定的wz名称，在advTree1中寻找第一个对应的wz_file节点。
        /// </summary>
        /// <param Name="wzName">要寻找的wz名称，不包含".wz"后缀。</param>
        /// <returns></returns>
        private Node findWzFileTreeNode(string wzName)
        {
            Wz_Type type = ParseType(wzName);
            if (type == Wz_Type.Unknown)
            {
                return null;
            }

            foreach (var wzs in this.openedWz)
            {
                foreach (var wzf in wzs.wz_files)
                {
                    if (wzf.Type == type)
                    {
                        Node node = findWzFileTreeNode(wzf);
                        if (node != null)
                        {
                            return node;
                        }
                    }
                }
            }

            return null;
        }

        private Wz_Type ParseType(string wzName)
        {
            Wz_Type type;
            try
            {
                type = (Wz_Type)Enum.Parse(typeof(Wz_Type), wzName, true);
            }
            catch
            {
                type = Wz_Type.Unknown;
            }

            return type;
        }

        private Node findWzFileTreeNode(Wz_File wzFile)
        {
            foreach (Node baseNode in advTree1.Nodes)
            {
                Wz_File wz_f = baseNode.AsWzNode()?.Value as Wz_File;
                if (wz_f != null)
                {
                    if (wz_f == wzFile)
                    {
                        return baseNode;
                    }
                    else if (wz_f.Type == Wz_Type.Base)
                    {
                        foreach (Node wzNode in baseNode.Nodes)
                        {
                            if ((wz_f = wzNode.AsWzNode()?.Value as Wz_File) != null && wz_f == wzFile)
                            {
                                return wzNode;
                            }
                        }
                    }
                }
            }
            return null;
        }

        private Node findChildTreeNode(Node parent, string[] path)
        {
            if (parent == null || path == null)
                return null;
            for (int i = 0; i < path.Length; i++)
            {
                bool find = false;
                foreach (Node subNode in parent.Nodes)
                {
                    if (subNode.Text == path[i])
                    {
                        parent = subNode;
                        find = true;
                        break;
                    }
                }
                if (!find)
                {
                    return null;
                }
            }
            return parent;
        }
        #endregion

        #region contextMenuStrip1
        private void contextMenuStrip1_Opening(object sender, CancelEventArgs e)
        {
            // Base.wz（Unity クライアントを除く）のときのみ表示します。
            Wz_Node node = advTree1.SelectedNode?.AsWzNode();
            tsmi1AppendMinorPatch.Visible = !IsUnityNode(node)
                && node?.Value is Wz_File wzFile
                && wzFile.Type == Wz_Type.Base
                && !wzFile.IsSubDir;
        }

        /// <summary>マイナーパッチで新規作成されたノードを、ツリー（<paramref name="rootTreeNode"/> 配下）へ追加します。</summary>
        private void AddCreatedPatchNodesToTree(Node rootTreeNode, Wz_Node rootWzNode, IEnumerable<Wz_Node> createdNodes)
        {
            foreach (Wz_Node created in createdNodes)
            {
                // created から rootWzNode までの経路を作り、ツリー側を辿ります。
                var chain = new List<Wz_Node>();
                Wz_Node cursor = created.ParentNode;
                while (cursor != null && cursor != rootWzNode)
                {
                    chain.Insert(0, cursor);
                    cursor = cursor.ParentNode;
                }
                if (cursor != rootWzNode)
                {
                    continue;
                }

                Node treeCursor = rootTreeNode;
                foreach (Wz_Node wzNode in chain)
                {
                    treeCursor = treeCursor?.Nodes.Cast<Node>().FirstOrDefault(n => n.AsWzNode() == wzNode);
                }
                if (treeCursor != null && !treeCursor.Nodes.Cast<Node>().Any(n => n.AsWzNode() == created))
                {
                    treeCursor.Nodes.Add(createNode(created));
                }
            }
        }

        private async void tsmi1AppendMinorPatch_Click(object sender, EventArgs e)
        {
            Wz_Node node = advTree1.SelectedNode?.AsWzNode();
            if (!(node?.Value is Wz_File wzFile) || wzFile.Type != Wz_Type.Base || wzFile.WzStructure == null)
            {
                return;
            }

            string fileName;
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "マイナーパッチファイル（Data.wz）を選択してください。";
                dlg.Filter = "Data.wz (マイナー修正ファイル)|*.wz;*.img|すべてのファイル|*.*";
                dlg.FileName = "Data.wz";
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                fileName = dlg.FileName;
            }

            try
            {
                var result = wzFile.WzStructure.AppendMinorPatch(fileName);
                if (result.CreatedNodes.Count > 0 && advTree1.SelectedNode != null)
                {
                    this.AddCreatedPatchNodesToTree(advTree1.SelectedNode, node, result.CreatedNodes);
                }
                if (result.AppliedCount > 0 && advTree1.SelectedNode != null)
                {
                    // 表示名のみ変更します（Wz_Node.Text は型判定などに使われるため変更しません）。
                    advTree1.SelectedNode.Text = node.Text + "+" + string.Join("+", wzFile.WzStructure.MinorPatchNames);
                }
                labelItemStatus.Text = $"マイナーパッチを適用しました: {result.AppliedCount} 件 (うち削除: {result.RemovedCount} 件、新規: {result.CreatedNodes.Count} 件、スキップ: {result.Skipped.Count} 件)";
                // String/Item/Etc/Quest が変更された場合は StringLinker を再読み込みします。
                if (result.AffectedTypes.Overlaps(new[] { Wz_Type.String, Wz_Type.Item, Wz_Type.Etc, Wz_Type.Quest }))
                {
                    labelItemStatus.Text = "StringLinkerを再読み込み中...";
                    bool linked = await Task.Run(() => this.LoadStringLinker());
                    labelItemStatus.Text = $"マイナーパッチを適用しました: {result.AppliedCount} 件 (うち削除: {result.RemovedCount} 件、新規: {result.CreatedNodes.Count} 件、スキップ: {result.Skipped.Count} 件)"
                        + (linked ? "、StringLinkerを更新しました" : "、StringLinkerの更新に失敗しました");
                }                if (result.Skipped.Count > 0)
                {
                    string list = string.Join("\r\n", result.Skipped.Take(10));
                    if (result.Skipped.Count > 10)
                    {
                        list += $"\r\n... 他 {result.Skipped.Count - 10} 件";
                    }
                    MessageBoxEx.Show(this, $"適用先が見つからなかったため、{result.Skipped.Count} 件をスキップしました。\r\n\r\n{list}", "マイナーパッチ");
                }
            }
            catch (Exception ex)
            {
                MessageBoxEx.Show(this, ex.ToString(), LocalizedString_JP.COMMON_ERROR);
            }
        }

        private void tsmi1Sort_Click(object sender, EventArgs e)
        {
            if (openedWz.Count > 0)
            {
                var sw = Stopwatch.StartNew();
                advTree1.BeginUpdate();
                try
                {
                    advTree1.ClearAndDisposeAllNodes();
                    foreach (Wz_Structure wz in openedWz)
                    {
                        sortWzNode(wz.WzNode);
                        Node node = createNode(wz.WzNode);
                        node.Expand();
                        advTree1.Nodes.Add(node);
                    }
                }
                finally
                {
                    advTree1.EndUpdate();
                    sw.Stop();
                }
                GC.Collect();
                labelItemStatus.Text = $"{sw.ElapsedMilliseconds}ミリ秒でソートされました。";
            }
            else
            {
                labelItemStatus.Text = "並べ替えに失敗しました: WZ ファイルが開かれませんでした。";
            }
        }

        private async void tsmi1Export_Click(object sender, EventArgs e)
        {
            Wz_Node node = advTree1.SelectedNode?.AsWzNode();
            Wz_Image img = node.GetValue<Wz_Image>();
            if (img != null)
            {
                SaveFileDialog dlg = new SaveFileDialog();
                dlg.DefaultExt = ".img";
                dlg.FileName = img.Name;
                dlg.Filter = "IMG (*.img)|*.img";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    FileStream fs = null;
                    try
                    {
                        fs = new FileStream(dlg.FileName, FileMode.Create, FileAccess.Write);
                        var s = img.OpenRead();
                        s.Position = 0;
                        s.CopyTo(fs);
                        fs.Close();
                        labelItemStatus.Text = "エクスポートされた: " + img.Name;
                    }
                    catch (Exception ex)
                    {
                        fs?.Close();
                        ToastNotification.Show(this, $"エラー: {ex.Message}", null, 3000, eToastGlowColor.Red, eToastPosition.TopCenter);
                    }
                }
            }
            else if (node != null)
            {
                FolderBrowserDialog dlg = new FolderBrowserDialog();
                dlg.Description = "エクスポートするフォルダを選択してください。";
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                string exportedFolder = dlg.SelectedPath;
                if (!Directory.Exists(Path.Combine(exportedFolder, node.FullPathToFile)))
                {
                    Directory.CreateDirectory(Path.Combine(exportedFolder, node.FullPathToFile));
                }
                labelItemStatus.Text = "エクスポート中";
                progressBarItem1.Value = 0;
                progressBarItem1.Visible = true;
                await Task.Run(() =>
                {
                    foreach (Wz_Node wz_Node in node.Nodes)
                    {
                        Wz_Image wzImage = wz_Node.GetValue<Wz_Image>();
                        if (wzImage != null)
                        {
                            try
                            {
                                string fileName = Path.Combine(Path.Combine(exportedFolder, node.FullPathToFile), wzImage.Name);
                                dumpImgToFile(wzImage, fileName);
                            }
                            catch (Exception ex)
                            {
                                ToastNotification.Show(this, $"エラー: {ex.Message}", null, 3000, eToastGlowColor.Red, eToastPosition.TopCenter);
                                break;
                            }
                        }
                        else
                        {
                            recurseImgDirectory(wz_Node, exportedFolder);
                        }
                    }
                });
                progressBarItem1.Visible = false;
                labelItemStatus.Text = "エクスポートされた: " + exportedFolder;
            }
            else
            {
                MessageBoxEx.Show("エクスポートする IMG を選択します。");
                return;
            }
        }

        private void dumpImgToFile(Wz_Image img, string path)
        {
            if (img == null || string.IsNullOrEmpty(path))
            {
                return;
            }
            try
            {
                this.Invoke((System.Windows.Forms.MethodInvoker)(() =>
                {
                    labelItemStatus.Text = "エクスポート中: " + img.Name;
                }));
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    var s = img.OpenRead();
                    s.Position = 0;
                    s.CopyTo(fs);
                }
            }
            catch (Exception ex)
            {
                throw ex;
            }
        }

        private void recurseImgDirectory(Wz_Node node, string directory)
        {
            if (!Directory.Exists(Path.Combine(directory, node.FullPathToFile)))
            {
                Directory.CreateDirectory(Path.Combine(directory, node.FullPathToFile));
            }
            foreach (Wz_Node subNode in node.Nodes)
            {
                Wz_Image subImg = subNode.GetValue<Wz_Image>();
                if (subImg != null)
                {
                    string fileName = Path.Combine(Path.Combine(directory, node.FullPathToFile), subImg.Name);
                    try
                    {
                        dumpImgToFile(subImg, fileName);
                    }
                    catch (Exception ex)
                    {
                        throw ex;

                    }
                }
                else
                {
                    recurseImgDirectory(subNode, directory);
                }
            }
        }

        private async void tsmi1DumpAsXml_Click(object sender, EventArgs e)
        {
            Wz_Node node = advTree1.SelectedNode?.AsWzNode();
            Wz_Image img = node.GetValue<Wz_Image>();
            if (img != null)
            {
                SaveFileDialog dlg = new SaveFileDialog();
                dlg.DefaultExt = ".xml";
                dlg.Filter = "XML (*.xml)|*.xml";
                dlg.FileName = img.Node.FullPathToFile.Replace('\\', '.') + ".xml";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    FileStream fs = null;
                    try
                    {
                        fs = new FileStream(dlg.FileName, FileMode.Create, FileAccess.Write);
                        var xsetting = new XmlWriterSettings()
                        {
                            CloseOutput = false,
                            Indent = true,
                            Encoding = Encoding.UTF8,
                            CheckCharacters = true,
                            NewLineChars = Environment.NewLine,
                            NewLineOnAttributes = false,
                        };
                        var writer = XmlWriter.Create(fs, xsetting);
                        writer.WriteStartDocument(true);
                        img.Node.DumpAsXml(writer);
                        writer.WriteEndDocument();
                        writer.Close();

                        labelItemStatus.Text = "エクスポートされた: " + img.Name + "を XML として";
                    }
                    catch (Exception ex)
                    {
                        ToastNotification.Show(this, $"エラー: {ex.Message}", null, 3000, eToastGlowColor.Red, eToastPosition.TopCenter);
                    }
                    finally
                    {
                        if (fs != null)
                        {
                            fs.Close();
                        }
                    }
                }
            }
            // else if (node != null)
            // {
            //     FolderBrowserDialog dlg = new FolderBrowserDialog();
            //     dlg.Description = "エクスポートするフォルダを選択してください。";
            //     if (dlg.ShowDialog(this) != DialogResult.OK)
            //     {
            //         return;
            //     }
            //     string exportedFolder = dlg.SelectedPath;
            //     if (!Directory.Exists(Path.Combine(exportedFolder, node.FullPathToFile)))
            //     {
            //         Directory.CreateDirectory(Path.Combine(exportedFolder, node.FullPathToFile));
            //     }
            //     labelItemStatus.Text = "エクスポート中";
            //     progressBarItem1.Value = 0;
            //     progressBarItem1.Visible = true;

            //     await Task.Run(() =>
            //     {
            //         foreach (Wz_Node wz_Node in node.Nodes)
            //         {
            //             Wz_Image wzImage = wz_Node.GetValue<Wz_Image>();
            //             if (wzImage != null)
            //             {
            //                 try
            //                 {
            //                     string fileName = Path.Combine(Path.Combine(exportedFolder, node.FullPathToFile), wzImage.Name + ".xml");
            //                     dumpXmlToFile(wz_Node, fileName);
            //                 }
            //                 catch (Exception ex)
            //                 {
            //                     ToastNotification.Show(this, $"エラー: {ex.Message}", null, 3000, eToastGlowColor.Red, eToastPosition.TopCenter);
            //                     break;
            //                 }
            //             }
            //             else
            //             {
            //                 recurseXmlDirectory(wz_Node, exportedFolder);
            //             }
            //         }
            //     });
            //     progressBarItem1.Visible = false;
            //     labelItemStatus.Text = "エクスポートされた: " + exportedFolder;
            // }
            else
            {
                MessageBoxEx.Show("XMLファイルのバッチエクスポートはまだ実装されていません。");
                return;
            }
        }

        private void dumpXmlToFile(Wz_Node node, string path)
        {
            if (node == null || string.IsNullOrEmpty(path))
            {
                return;
            }
            try
            {
                this.Invoke((System.Windows.Forms.MethodInvoker)(() =>
                {
                    labelItemStatus.Text = "エクスポート中: " + node.GetValue<Wz_Image>().Name;
                }));
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    var xsetting = new XmlWriterSettings()
                    {
                        CloseOutput = false,
                        Indent = true,
                        Encoding = Encoding.UTF8,
                        CheckCharacters = true,
                        NewLineChars = Environment.NewLine,
                        NewLineOnAttributes = false,
                    };
                    var writer = XmlWriter.Create(fs, xsetting);
                    writer.WriteStartDocument(true);
                    node.DumpAsXml(writer);
                    writer.WriteEndDocument();
                    writer.Close();
                }
            }
            catch (Exception ex)
            {
                throw ex;
            }
        }

        private void recurseXmlDirectory(Wz_Node node, string directory)
        {
            if (!Directory.Exists(Path.Combine(directory, node.FullPathToFile)))
            {
                Directory.CreateDirectory(Path.Combine(directory, node.FullPathToFile));
            }
            foreach (Wz_Node subNode in node.Nodes)
            {
                Wz_Image subImg = subNode.GetValue<Wz_Image>();
                if (subImg != null)
                {
                    string fileName = Path.Combine(Path.Combine(directory, node.FullPathToFile), subImg.Name + ".xml");
                    try
                    {
                        dumpXmlToFile(subNode, fileName);
                    }
                    catch (Exception ex)
                    {
                        throw ex;

                    }
                }
                else
                {
                    recurseXmlDirectory(subNode, directory);
                }
            }
        }

        private async void tsmi1UpdateStringLinker_Click(object sender, EventArgs e)
        {
            Wz_Node selectedNode = advTree1.SelectedNode?.AsWzNode();
            Wz_Node stringNode = selectedNode?.FindNodeByPath("String") ?? selectedNode?.FindNodeByPath("String.img", true);
            Wz_Node itemNode = selectedNode?.FindNodeByPath("Item") ?? selectedNode?.FindNodeByPath("Item.img", true);
            Wz_Node etcNode = selectedNode?.FindNodeByPath("Etc") ?? selectedNode?.FindNodeByPath("Etc.img", true);
            Wz_Node questNode = selectedNode?.FindNodeByPath("Quest") ?? selectedNode?.FindNodeByPath("Quest.img", true);

            bool r = false;

            btnItemOpenWz.Enabled = false;
            btnItemOpenImg.Enabled = false;
            buttonItemClose.Enabled = false;
            buttonItemCloseAll.Enabled = false;
            buttonItemSearchWz.Enabled = false;
            buttonItemSearchString.Enabled = false;
            galleryContainerRecent.Enabled = false;

            await Task.Run(() =>
            {
                QueryPerformance.Start();
                labelItemStatus.Text = "StringLinkerアップデート中...";
                UnityAssetDocument unityDoc = this.FindUnityDocument(advTree1.SelectedNode);
                if (unityDoc != null && unityDoc.StringTables != null)
                {
                    // Unity 資料集的字串表是整體重建，選取的子樹不另外 Update。
                    r = this.LoadStringLinker();
                }
                else
                {
                    r = this.LoadStringLinker() && stringLinker.Update(stringNode, itemNode, etcNode, questNode); //reset(needed?) and update
                }
                QueryPerformance.End();
            });
            if (r)
            {
                double ms = (Math.Round(QueryPerformance.GetLastInterval(), 4) * 1000);
                labelItemStatus.Text = "StringLinkerアップデート完了。時間が経過した：" + ms + "ミリ秒";
            }
            else
            {
                MessageBoxEx.Show("StringLinkerの更新に失敗しました。", "エラー");
            }


            btnItemOpenWz.Enabled = true;
            btnItemOpenImg.Enabled = true;
            buttonItemClose.Enabled = true;
            buttonItemCloseAll.Enabled = true;
            buttonItemSearchWz.Enabled = true;
            buttonItemSearchString.Enabled = true;
            galleryContainerRecent.Enabled = true;
        }

        private async void tsmi1ExportSound_Click(object sender, EventArgs e)
        {
            Wz_Node soundNode = advTree1.SelectedNode?.AsWzNode();
            if (soundNode != null && soundNode.Value is Wz_Image)
            {
                FolderBrowserDialog dlg = new FolderBrowserDialog();
                dlg.Description = "エクスポートするフォルダを選択してください。";
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                string exportedFolder = Path.Combine(dlg.SelectedPath, soundNode.FullPathToFile);
                if (!Directory.Exists(exportedFolder))
                {
                    Directory.CreateDirectory(exportedFolder);
                }
                labelItemStatus.Text = "エクスポート中";
                progressBarItem1.Value = 0;
                progressBarItem1.Visible = true;
                await Task.Run(() =>
                {
                    Wz_Image soundImage = soundNode.GetValue<Wz_Image>();
                    if (soundImage.TryExtract())
                    {
                        BatchExportSound(soundImage.Node, exportedFolder);
                    }
                });
                progressBarItem1.Visible = false;
                labelItemStatus.Text = "エクスポートされた: " + exportedFolder;
            }
            else
            {
                using (FrmSoundExport frm = new FrmSoundExport(styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark))
                {
                    foreach (var img in soundNode.Nodes)
                    {
                        frm.AddSoundEntry(img.Text);
                    }
                    if (frm.ShowDialog() == DialogResult.OK)
                    {
                        string exportedFolder = Path.Combine(frm.ExportFolderPath, soundNode.FullPathToFile);
                        if (!Directory.Exists(exportedFolder))
                        {
                            Directory.CreateDirectory(exportedFolder);
                        }
                        labelItemStatus.Text = "エクスポート中";
                        progressBarItem1.Value = 0;
                        progressBarItem1.Visible = true;
                        await Task.Run(() =>
                        {
                            foreach (var img in soundNode.Nodes)
                            {
                                if (!frm.SelectedSoundCodes.Contains(img.Text))
                                {
                                    continue;
                                }
                                Wz_Image image = img.GetValue<Wz_Image>();
                                if (image.TryExtract())
                                {
                                    if (!Directory.Exists(Path.Combine(exportedFolder, img.Text)))
                                    {
                                        Directory.CreateDirectory(Path.Combine(exportedFolder, img.Text));
                                    }
                                    BatchExportSound(image.Node, Path.Combine(exportedFolder, img.Text));
                                }
                            }
                        });
                        progressBarItem1.Visible = false;
                        labelItemStatus.Text = "エクスポートされた: " + exportedFolder;
                    }
                }
            }
        }

        private void BatchExportSound(Wz_Node node, string path)
        {
            foreach (Wz_Node child in node.Nodes)
            {
                if (child.Value is Wz_Sound sound)
                {
                    string soundName = child.Text;
                    this.Invoke((System.Windows.Forms.MethodInvoker)(() =>
                    {
                        labelItemStatus.Text = $"エクスポート中: {soundName}";
                    }));
                    byte[] soundData = sound.ExtractSound();
                    if (soundData == null || soundData.Length <= 0)
                    {
                        continue;
                    }
                    switch (sound.SoundType)
                    {
                        case Wz_SoundType.Mp3: soundName += ".mp3"; break;
                        case Wz_SoundType.Pcm: soundName += ".wav"; break;
                        case Wz_SoundType.Ogg: soundName += ".ogg"; break;
                    }

                    FileStream fs = null;
                    try
                    {
                        fs = new FileStream(Path.Combine(path, RemoveInvalidFileNameChars(soundName)), FileMode.Create, FileAccess.Write);
                        fs.Write(soundData, 0, soundData.Length);
                    }
                    catch
                    {
                    }
                    finally
                    {
                        fs?.Close();
                    }
                }
                else if (child.Value == null && child.Nodes.Count > 0)
                {
                    string subDirPath = Path.Combine(path, RemoveInvalidFileNameChars(child.Text));
                    if (!Directory.Exists(subDirPath))
                    {
                        Directory.CreateDirectory(subDirPath);
                    }
                    BatchExportSound(child, subDirPath);
                }
            }
        }

        private async void tsmi1SaveImgList_Click(object sender, EventArgs e)
        {
            Wz_Node node = advTree1.SelectedNode?.AsWzNode();
            Wz_Image img = node.GetValue<Wz_Image>();
            if (img != null)
            {
                MessageBoxEx.Show("エクスポートするディレクトリを選択します。");
                return;
            }
            else if (node != null)
            {
                SaveFileDialog dlg = new SaveFileDialog();
                dlg.DefaultExt = ".txt";
                dlg.FileName = RemoveInvalidFileNameChars(node.FullPathToFile) + ".txt";
                dlg.Filter = "TXT (*.txt)|*.txt";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    StreamWriter sw = new StreamWriter(dlg.FileName);
                    try
                    {
                        foreach (Wz_Node wz_Node in node.Nodes)
                        {
                            Wz_Image wzImage = wz_Node.GetValue<Wz_Image>();
                            if (wzImage != null)
                            {
                                try
                                {
                                    sw.WriteLine(wzImage.Name);
                                }
                                catch (Exception ex)
                                {
                                    ToastNotification.Show(this, $"エラー: {ex.Message}", null, 3000, eToastGlowColor.Red, eToastPosition.TopCenter);
                                    break;
                                }
                            }
                        }
                        sw?.Close();
                        labelItemStatus.Text = "エクスポートされた: " + dlg.FileName;
                    }
                    catch (Exception ex)
                    {
                        sw?.Close();
                        ToastNotification.Show(this, $"エラー: {ex.Message}", null, 3000, eToastGlowColor.Red, eToastPosition.TopCenter);
                    }
                }
            }
            else
            {
                MessageBoxEx.Show("エクスポートするディレクトリを選択します。");
                return;
            }
        }
        #endregion

        #region Tools菜单事件和方法
        private void buttonItemSearchWz_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(textBoxItemSearchWz.Text))
                return;
            if (comboBoxItem1.SelectedIndex == -1)
            {
                comboBoxItem1.SelectedIndex = 0;
            }

            switch (comboBoxItem1.SelectedIndex)
            {
                case 0:
                    searchAdvTree(advTree1, 0, textBoxItemSearchWz.Text, checkBoxItemExact1.Checked, checkBoxItemRegex1.Checked);
                    break;
                case 1:
                    searchAdvTree(advTree2, 0, textBoxItemSearchWz.Text, checkBoxItemExact1.Checked, checkBoxItemRegex1.Checked);
                    break;
                case 2:
                    searchAdvTree(advTree3, 1, textBoxItemSearchWz.Text, checkBoxItemExact1.Checked, checkBoxItemRegex1.Checked);
                    break;
                case 3:
                    searchAdvTreeEx(advTree3, 0, 1, textBoxItemSearchWz.Text);
                    break;
                case 4: //full path
                    searchAdvTreeFullPath(textBoxItemSearchWz.Text);
                    break;
            }
        }

        private void searchAdvTree(AdvTree advTree, int cellIndex, string searchText, bool exact, bool regex)
        {
            if (string.IsNullOrEmpty(searchText))
                return;

            try
            {
                Node searchNode = searchAdvTree(advTree, cellIndex, searchText, exact, regex, true);
                advTree.SelectedNode = searchNode;
                if (searchNode == null)
                    MessageBoxEx.Show("検索結果が見つかりませんでした。", LocalizedString_JP.COMMON_ERROR);
            }
            catch (Exception ex)
            {
                MessageBoxEx.Show(this, ex.Message, LocalizedString_JP.COMMON_ERROR, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void searchAdvTreeEx(AdvTree advTree, int cellIndex1, int cellIndex2, string searchText)
        {
            if (string.IsNullOrEmpty(searchText))
                return;

            try
            {
                if (advTree.Nodes.Count == 0)
                    return;

                Node searchNode = null;

                // split input by ','
                var searchText1 = "^" + searchText.Split(',')[0] + "$";
                var searchText2 = "^" + searchText.Split(',')[1] + "$";

                if (string.IsNullOrEmpty(searchText2))
                    return;

                Regex r1 = new Regex(searchText1, RegexOptions.IgnoreCase);
                Regex r2 = new Regex(searchText2, RegexOptions.IgnoreCase);

                foreach (var node in findNextNode(advTree))
                {
                    if (node != null && node.Cells.Count > Math.Max(cellIndex1, cellIndex2) && r1.IsMatch(node.Cells[cellIndex1].Text) && r2.IsMatch(node.Cells[cellIndex2].Text))
                    {
                        searchNode = node;
                        break;
                    }
                }

                advTree.SelectedNode = searchNode;
                if (searchNode == null)
                    MessageBoxEx.Show("検索結果がありません。", "エラー");
            }
            catch (Exception ex)
            {
                MessageBoxEx.Show(this, ex.Message, "エラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private Node searchAdvTree(AdvTree advTree, int cellIndex, string searchText, bool exact, bool isRegex, bool ignoreCase)
        {
            if (advTree.Nodes.Count == 0)
                return null;

            if (isRegex)
            {
                Regex r = new Regex(searchText, ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
                foreach (var node in findNextNode(advTree))
                {
                    if (node != null && node.Cells.Count > cellIndex && r.IsMatch(node.Cells[cellIndex].Text))
                    {
                        return node;
                    }
                }
            }
            else
            {
                string[] pattern = searchText.Split('\\');
                foreach (var node in findNextNode(advTree))
                {
                    if (checkSearchNodeText(node, cellIndex, pattern, exact, ignoreCase))
                    {
                        return node;
                    }
                }
            }

            return null;
        }

        private void searchAdvTreeFullPath(string fullPath)
        {
            string[] pathSegments = fullPath.Split('/');

            bool isNodePathMatches(string pathSegment, string nodeName, StringComparison stringComparison)
            {
                if (string.Equals(pathSegment, nodeName, stringComparison))
                {
                    return true;
                }
                int pathExtIndex = pathSegment.LastIndexOf('.');
                int nodeExtIndex = nodeName.LastIndexOf(".");
                if (pathExtIndex != -1 || nodeExtIndex != -1)
                {
                    ReadOnlySpan<char> pathWithoutExt = pathExtIndex == -1 ? pathSegment.AsSpan() : pathSegment.AsSpan(0, pathExtIndex);
                    ReadOnlySpan<char> nodeWithoutExt = nodeExtIndex == -1 ? nodeName.AsSpan() : nodeName.AsSpan(0, nodeExtIndex);
                    return pathWithoutExt.Equals(nodeWithoutExt, stringComparison);
                }
                return false;
            }

            IEnumerable<(Node result, int resultPathLevel)> searchNode(Node treeNode, int pathLevel)
            {
                string pathSegment = pathSegments[pathLevel];
                if (isNodePathMatches(pathSegment, treeNode.Text, StringComparison.OrdinalIgnoreCase))
                {
                    if (treeNode.Nodes.Count == 0 || pathLevel == pathSegments.Length - 1)
                    {
                        yield return (treeNode, pathLevel);
                    }
                    foreach (Node childNode in treeNode.Nodes)
                    {
                        foreach (var resultTuple in searchNode(childNode, pathLevel + 1))
                        {
                            yield return resultTuple;
                        }
                    }
                }
            }

            foreach (var node in findNextNode(this.advTree1))
            {
                foreach ((Node result, int resultPathLevel) in searchNode(node, 0))
                {
                    if (resultPathLevel == pathSegments.Length - 1)
                    {
                        this.advTree1.SelectedNode = node;
                        return;
                    }

                    var wzNode = result.AsWzNode();
                    if (wzNode != null && wzNode.Value is Wz_Image wzImg && wzImg.TryExtract(out _))
                    {
                        // find remaining path in wzImg
                        wzNode = wzImg.Node;
                        for (int i = resultPathLevel + 1; i < pathSegments.Length; i++)
                        {
                            string pathSegment = pathSegments[i];
                            wzNode = wzNode.Nodes.FirstOrDefault(child => isNodePathMatches(pathSegment, child.Text, StringComparison.OrdinalIgnoreCase));
                            if (wzNode == null)
                            {
                                break;
                            }
                        }
                        if (wzNode != null && this.OnSelectedWzNode(wzNode))
                        {
                            return;
                        }
                    }
                }
            }

            this.advTree1.SelectedNode = null;
            MessageBoxEx.Show(this, "検索は終了しました。");
        }

        private IEnumerable<Node> findNextNode(AdvTree advTree)
        {
            var node = advTree.SelectedNode;
            if (node == null)
            {
                node = advTree.Nodes[0];
                yield return node;
            }

            var levelStack = new Stack<int>();
            int index = node.Index + 1;

            while (true)
            {
                if (node.Nodes.Count > 0)
                {
                    levelStack.Push(index);
                    index = 0;
                    yield return node = node.Nodes[index++];
                    continue;
                }

                NodeCollection owner;

                while (index >= (owner = (node.Parent?.Nodes ?? advTree.Nodes)).Count)
                {
                    node = node.Parent;
                    if (node == null)
                    {
                        yield break;
                    }
                    if (levelStack.Count > 0)
                    {
                        index = levelStack.Pop();
                    }
                    else
                    {
                        index = node.Index + 1;
                    }
                }

                yield return node = owner[index++];
            }
        }

        private bool checkSearchNodeText(Node node, int cellIndex, string[] searchTextArray, bool exact, bool ignoreCase)
        {
            if (node == null || searchTextArray == null || searchTextArray.Length == 0)
                return false;
            for (int i = searchTextArray.Length - 1; i >= 0; i--)
            {
                if (node == null || node.Cells.Count <= cellIndex)
                    return false;
                if (exact)
                {
                    if (string.Compare(node.Cells[cellIndex].Text, searchTextArray[i], ignoreCase) != 0)
                        return false;
                }
                else
                {
                    if (ignoreCase ? node.Cells[cellIndex].Text.IndexOf(searchTextArray[i], StringComparison.CurrentCultureIgnoreCase) < 0 :
                        !node.Cells[cellIndex].Text.Contains(searchTextArray[i]))
                        return false;
                }

                node = node.Parent;
            }
            return true;
        }

        private void textBoxItemSearchWz_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                if (!buttonItemSearchWz.Enabled) return;
                buttonItemSearchWz_Click(buttonItemSearchWz, EventArgs.Empty);
            }
        }

        private void buttonItemSearchString_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(textBoxItemSearchString.Text))
                return;
            QueryPerformance.Start();
            if (!this.stringLinker.HasValues)
            {
                if (!this.LoadStringLinker())
                {
                    MessageBoxEx.Show("Base.wzを選択します。", LocalizedString_JP.COMMON_ERROR);
                    return;
                }
                QueryPerformance.End();
                double ms = (Math.Round(QueryPerformance.GetLastInterval(), 4) * 1000);
                labelItemStatus.Text = "文字列テーブルのリンクがリセットされました。 時間が経過した：" + ms + "ミリ秒";
            }
            if (comboBoxItem2.SelectedIndex < 0)
                comboBoxItem2.SelectedIndex = 0;

            List<Dictionary<int, StringResult>> dicts = new List<Dictionary<int, StringResult>>();
            switch (comboBoxItem2.SelectedIndex)
            {
                case 0:
                    dicts.Add(stringLinker.StringEqp);
                    dicts.Add(stringLinker.StringGuildCastleGuildResearch);
                    dicts.Add(stringLinker.StringGuildCastlePersonalResearch);
                    dicts.Add(stringLinker.StringItem);
                    dicts.Add(stringLinker.StringMap);
                    dicts.Add(stringLinker.StringMob);
                    dicts.Add(stringLinker.StringNpc);
                    dicts.Add(stringLinker.StringQuest);
                    dicts.Add(stringLinker.StringRoguelikeSkill);
                    dicts.Add(stringLinker.StringSkill);
                    dicts.Add(stringLinker.StringSetItem);
                    dicts.Add(stringLinker.StringAchievement);
                    break;
                case 1:
                    dicts.Add(stringLinker.StringEqp);
                    break;
                case 2:
                    dicts.Add(stringLinker.StringItem);
                    break;
                case 3:
                    dicts.Add(stringLinker.StringMap);
                    break;
                case 4:
                    dicts.Add(stringLinker.StringMob);
                    break;
                case 5:
                    dicts.Add(stringLinker.StringNpc);
                    break;
                case 6:
                    dicts.Add(stringLinker.StringQuest);
                    break;
                case 7:
                    dicts.Add(stringLinker.StringGuildCastleGuildResearch);
                    dicts.Add(stringLinker.StringGuildCastlePersonalResearch);
                    dicts.Add(stringLinker.StringRoguelikeSkill);
                    dicts.Add(stringLinker.StringSkill);
                    break;
                case 8:
                    dicts.Add(stringLinker.StringSetItem);
                    break;
                case 9:
                    dicts.Add(stringLinker.StringAchievement);
                    break;
            }

            listViewExString.BeginUpdate();
            try
            {
                listViewExString.Items.Clear();
                IEnumerable<KeyValuePair<int, StringResult>> results = searchStringLinker(dicts, textBoxItemSearchString.Text, checkBoxItemExact2.Checked, checkBoxItemRegex2.Checked, buttonItemIgnoreArticles.Checked);
                foreach (KeyValuePair<int, StringResult> kv in results)
                {
                    string[] item = new string[] { kv.Key.ToString(), kv.Value.Name, kv.Value.Desc, kv.Value.FullPath };
                    listViewExString.Items.Add(new ListViewItem(item));
                }
            }
            catch (Exception ex)
            {
                MessageBoxEx.Show(ex.Message, LocalizedString_JP.COMMON_ERROR, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                listViewExString.EndUpdate();
            }            
        }

        private bool TryLoadStringWz()
        {
            foreach (Wz_Structure wz in openedWz)
            {
                foreach (Wz_File file in wz.wz_files)
                {
                    if (file.Type == Wz_Type.String && this.stringLinker.Load(file, null, null, null))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private Wz_File findStringWz()
        {
            foreach (Wz_Structure wz in openedWz)
            {
                foreach (Wz_File file in wz.wz_files)
                {
                    if (file.Type == Wz_Type.String && file.Node.Nodes.Count > 0)
                    {
                        return file;
                    }
                }
            }
            return null;
        }

        private Wz_File findItemWz()
        {
            foreach (Wz_Structure wz in openedWz)
            {
                foreach (Wz_File file in wz.wz_files)
                {
                    if (file.Type == Wz_Type.Item && file.Node.Nodes.Count > 0)
                    {
                        return file;
                    }
                }
            }
            return null;
        }

        private Wz_File findEtcWz()
        {
            foreach (Wz_Structure wz in openedWz)
            {
                foreach (Wz_File file in wz.wz_files)
                {
                    if (file.Type == Wz_Type.Etc && file.Node.Nodes.Count > 0)
                    {
                        return file;
                    }
                }
            }
            return null;
        }

        private Wz_File findQuestWz()
        {
            foreach (Wz_Structure wz in openedWz)
            {
                foreach (Wz_File file in wz.wz_files)
                {
                    if (file.Type == Wz_Type.Quest && file.Node.Nodes.Count > 0)
                    {
                        return file;
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// 依目前開啟的資料集載入字串表：優先使用 WZ，其次使用 Unity 資料集
        /// （String/&lt;region&gt;/&lt;category&gt;）。
        /// </summary>
        private bool LoadStringLinker()
        {
            Wz_File stringWz = findStringWz();
            Wz_File itemWz = findItemWz();
            Wz_File etcWz = findEtcWz();
            Wz_File questWz = findQuestWz();
            if (stringWz != null || itemWz != null || etcWz != null || questWz != null)
            {
                return this.stringLinker.Load(stringWz, itemWz, etcWz, questWz);
            }

            UnityAssetDocument unityDoc = this.openedUnitySources.Values
                .FirstOrDefault(doc => doc.StringTables != null && doc.StringTables.HasValues);
            if (unityDoc != null)
            {
                this.stringLinker.Clear();
                return this.stringLinker.Load(
                    unityDoc.StringTables.StringNode,
                    unityDoc.StringTables.ItemNode,
                    unityDoc.StringTables.EtcNode,
                    unityDoc.StringTables.QuestNode);
            }

            this.stringLinker.Clear();
            return false;
        }

        /// <summary>找出 AdvTree 節點所屬的 Unity 資料集（往根節點找）。</summary>
        private UnityAssetDocument FindUnityDocument(Node node)
        {
            while (node != null)
            {
                if (node.Parent == null)
                {
                    UnityAssetDocument document;
                    return this.openedUnitySources.TryGetValue(node, out document) ? document : null;
                }
                node = node.Parent;
            }
            return null;
        }

        /// <summary>CJK 統合漢字(簡体字/繁体字・漢字)を 1 文字でも含むかを判定する。</summary>
        private static bool HasCjkIdeograph(string text)
        {
            if (string.IsNullOrEmpty(text))
                return false;
            foreach (char c in text)
            {
                if ((c >= '\u3400' && c <= '\u4DBF') || (c >= '\u4E00' && c <= '\u9FFF'))
                {
                    return true;
                }
            }
            return false;
        }

        private IEnumerable<KeyValuePair<int, StringResult>> searchStringLinker(IEnumerable<Dictionary<int, StringResult>> dicts, string key, bool exact, bool isRegex, bool ignoreArticles)
        {
            // 元のキーに加え、かな・全角/半角・簡体字/繁体字まで正規化したキーも用意する。
            string fullWidthKey = Translator.FullWidthKatakana(key);
            string cnKey = Translator.NormalizeForSearch(key);
            bool cnKeyHasHan = HasCjkIdeograph(key);

            string[] match = (key).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string[] match2 = (fullWidthKey).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string[] matchCn = (cnKey).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string[] articles = { "a", "an", "the" };
            if (ignoreArticles)
            {
                match = match.Where(word => !articles.Contains(word.ToLower())).ToArray();
                match2 = match2.Where(word => !articles.Contains(word.ToLower())).ToArray();
                matchCn = matchCn.Where(word => !articles.Contains(word.ToLower())).ToArray();
            }
            Regex re = null;
            Regex fullWidthRe = null;
            Regex cnRe = null;
            if (isRegex)
            {
                if (ignoreArticles)
                {
                    string pattern = string.Join(@"\s+(?:a|an|the)?\s*", match.Select(Regex.Escape));
                    string fullWidthPattern = string.Join(@"\s+(?:a|an|the)?\s*", match2.Select(Regex.Escape));
                    pattern = $@"\b{pattern}\b";
                    fullWidthPattern = $@"\b{fullWidthPattern}\b";
                    re = new Regex(pattern, RegexOptions.IgnoreCase);
                    fullWidthRe = new Regex(fullWidthPattern, RegexOptions.IgnoreCase);
                    if (cnKeyHasHan && matchCn.Length > 0)
                    {
                        string cnPattern = string.Join(@"\s+(?:a|an|the)?\s*", matchCn.Select(Regex.Escape));
                        cnPattern = $@"\b{cnPattern}\b";
                        cnRe = new Regex(cnPattern, RegexOptions.IgnoreCase);
                    }
                }
                else
                {
                    re = new Regex(key, RegexOptions.IgnoreCase);
                    fullWidthRe = new Regex(fullWidthKey, RegexOptions.IgnoreCase);
                    if (cnKeyHasHan)
                    {
                        cnRe = new Regex(cnKey, RegexOptions.IgnoreCase);
                    }
                }
            }

            foreach (Dictionary<int, StringResult> dict in dicts)
            {
                foreach (KeyValuePair<int, StringResult> kv in dict)
                {
                    if (exact)
                    {
                        // 従来の完全一致＋かな正規化での一致。
                        if (kv.Key.ToString() == key || kv.Value.Name == key || Translator.FullWidthKatakana(kv.Value.Name) == fullWidthKey)
                        {
                            yield return kv;
                        }
                        // 簡体字／繁体字の相互一致(クエリに漢字がある場合のみ)。
                        else if (cnKeyHasHan && !string.IsNullOrEmpty(kv.Value.Name) && Translator.NormalizeForSearch(kv.Value.Name) == cnKey)
                        {
                            yield return kv;
                        }
                    }
                    else if (isRegex)
                    {
                        if (re.IsMatch(kv.Key.ToString())
                            || (!string.IsNullOrEmpty(kv.Value.Name) && re.IsMatch(kv.Value.Name))
                            || (!string.IsNullOrEmpty(kv.Value.Name) && fullWidthRe.IsMatch(Translator.FullWidthKatakana(kv.Value.Name))))
                        {
                            yield return kv;
                        }
                        // 簡体字／繁体字の相互一致。
                        else if (cnRe != null && !string.IsNullOrEmpty(kv.Value.Name) && cnRe.IsMatch(Translator.NormalizeForSearch(kv.Value.Name)))
                        {
                            yield return kv;
                        }
                    }
                    else
                    {
                        string id = kv.Key.ToString();
                        bool r = true;
                        foreach (string str in (match.Concat(match2).ToArray()))
                        {
                            if (!(id.Contains(str) || (!string.IsNullOrEmpty(kv.Value.Name) && kv.Value.Name.Contains(str)) || (!string.IsNullOrEmpty(kv.Value.Name) && Translator.FullWidthKatakana(kv.Value.Name).Contains(str))))
                            {
                                r = false;
                                break;
                            }
                        }

                        // 簡体字／繁体字の相互一致(AND)。クエリに漢字が含まれる場合のみ判定する。
                        if (!r && cnKeyHasHan && !string.IsNullOrEmpty(kv.Value.Name) && matchCn.Length > 0)
                        {
                            r = true;
                            string nameCn = Translator.NormalizeForSearch(kv.Value.Name);
                            foreach (string str in matchCn)
                            {
                                if (!nameCn.Contains(str))
                                {
                                    r = false;
                                    break;
                                }
                            }
                        }

                        if (r)
                        {
                            yield return kv;
                        }
                    }
                }
            }
        }

        private void textBoxItemSearchString_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                if (!buttonItemSearchString.Enabled) return;
                buttonItemSearchString_Click(buttonItemSearchString, EventArgs.Empty);
            }
        }

        private void buttonItemSelectStringWz_Click(object sender, EventArgs e)
        {
            buttonItemSearchString.Enabled = false;
            Task.Run(() => selectStringWz());
        }

        private async void selectStringWz()
        {
            labelItemStatus.Text = "文字列テーブルを読み込んでいます...";
            Wz_File stringWzFile = advTree1.SelectedNode?.AsWzNode()?.FindNodeByPath("String").GetNodeWzFile();
            Wz_File itemWzFile = advTree1.SelectedNode?.AsWzNode()?.FindNodeByPath("Item").GetNodeWzFile();
            Wz_File etcWzFile = advTree1.SelectedNode?.AsWzNode()?.FindNodeByPath("Etc").GetNodeWzFile();
            Wz_File questWzFile = advTree1.SelectedNode?.AsWzNode()?.FindNodeByPath("Quest").GetNodeWzFile();
            if (stringWzFile == null || itemWzFile == null || etcWzFile == null)
            {
                UnityAssetDocument unityDoc = this.FindUnityDocument(advTree1.SelectedNode);
                if (unityDoc != null && unityDoc.StringTables != null)
                {
                    if (this.LoadStringLinker())
                    {
                        labelItemStatus.Text = "文字列テーブルのリンクがリセットされました。";
                    }
                    else
                    {
                        MessageBoxEx.Show(this, "文字列テーブルのリンクをリセットできません。", LocalizedString_JP.COMMON_ERROR);
                    }
                    buttonItemSearchString.Enabled = true;
                    return;
                }
                MessageBoxEx.Show(this, "Base.wzを選択します。", LocalizedString_JP.COMMON_ERROR);
                buttonItemSearchString.Enabled = true;
                return;
            }
            QueryPerformance.Start();
            bool r = stringLinker.Load(stringWzFile, itemWzFile, etcWzFile, questWzFile);
            QueryPerformance.End();
            if (r)
            {
                double ms = (Math.Round(QueryPerformance.GetLastInterval(), 4) * 1000);
                labelItemStatus.Text = "文字列テーブルのリンクがリセットされました。 時間が経過した：" + ms + "ミリ秒";
            }
            else
            {
                MessageBoxEx.Show(this, "文字列テーブルのリンクをリセットできません。", LocalizedString_JP.COMMON_ERROR);
            }
            buttonItemSearchString.Enabled = true;
        }

        private void buttonItemClearStringWz_Click(object sender, EventArgs e)
        {
            stringLinker.Clear();
            labelItemStatus.Text = "文字列テーブルのリンクがリセットされました。";
        }

        private void buttonItemIgnoreArticles_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            WcR2Config.Default.IgnoreArticles = buttonItemIgnoreArticles.Checked;
            ConfigManager.Save();
        }

        private void buttonItemPatcher_Click(object sender, EventArgs e)
        {
            foreach (Form form in Application.OpenForms)
            {
                if (form is FrmPatcher && !form.IsDisposed)
                {
                    form.Show();
                    form.BringToFront();
                    return;
                }
            }
            if (!WcR2Config.Default.NoPatcherPrompt)
            {
                DialogResult PatcherPromptResult = MessageBoxEx.Show("このゲームパッチャーは、JMSのV427アップデート以降は動作しません。\r\n" +
                "JMSを更新するには、「ゲームをダウンロード」をクリックして、\r\n" +
                "プロンプトが表示されたらゲームをインストールした場所を選択し、\r\n" +
                "「ゲームスタート」ボタンをクリックしてゲームを更新してプレイしてください。\r\n" +
                "JMS以外の公式キノコゲームクライアントにパッチを適用する場合は、この通知を無視しても問題ありません。\r\n\r\n" +
                "「OK」をクリックすると、この通知は再度表示されなくなります。", "注意", MessageBoxButtons.OKCancel);
                if (PatcherPromptResult == System.Windows.Forms.DialogResult.OK)
                {
                    ConfigManager.Reload();
                    WcR2Config.Default.NoPatcherPrompt = true;
                    ConfigManager.Save();
                }
            }
            FrmPatcher patcher = new FrmPatcher(this);
            var config = WcR2Config.Default;
            var defaultEnc = config?.WzEncoding?.Value ?? 0;
            if (defaultEnc != 0)
            {
                patcher.PatcherNoticeEncoding = Encoding.GetEncoding(defaultEnc);
            }
            patcher.Owner = this;
            patcher.Show();
        }

        private void buttonInstallGame_Click(object sender, EventArgs e)
        {
            int preferredRegion = WcR2Config.Default.PreferredClientRegion;
            string ngmProtocol = "ngm";
            string gameCode = "16785939@bb01";
            switch (preferredRegion)
            {
                default:
                    break;
                case 1:
                    gameCode = "589825";
                    break;
                case 2:
                    gameCode = "589826";
                    break;
                case 3:
                    ngmProtocol = "msul";
                    gameCode = "106690@d811";
                    break;
                case 4:
                    gameCode = "10100";
                    break;
                case 5:
                    gameCode = "59822";
                    break;
                case 6:
                    gameCode = "40600";
                    break;
            }
            switch (preferredRegion)
            {
                case 0:
                case 1:
                case 2:
                case 3:
                    if (!IsUriSchemeRegistered(ngmProtocol))
                    {
                        ngmInstallPrompt(ngmProtocol);
                        return;
                    }
                    else
                    {
                        try
                        {
#if NET6_0_OR_GREATER
                    Process.Start(new ProcessStartInfo
                    {
                        UseShellExecute = true,
                        FileName = ngmProtocol + "://launch/ -mode:install -game:'" + gameCode + "'",
                    });
#else
                            Process.Start(ngmProtocol + "://launch/ -mode:install -game:'" + gameCode + "'");
#endif
                        }
                        catch
                        {
                            ngmInstallPrompt(ngmProtocol);
                        }
                    }
                    return;
                case 4:
                case 5:
                case 6:
                    foreach (Form form in Application.OpenForms)
                    {
                        if (form is FrmGMSDownloader && !form.IsDisposed)
                        {
                            form.Show();
                            form.BringToFront();
                            return;
                        }
                    }
                    FrmGMSDownloader frm = new FrmGMSDownloader(styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark);
                    frm.Owner = this;
                    if (int.TryParse(gameCode, out int x))
                    {
                        frm.gameCode = x;
                    }
                    frm.Show();
                    return;
                default:
                    MessageBoxEx.Show(this, "Not implemented", "注意");
                    break;
            }
        }

        private void buttonGameStart_Click(object sender, EventArgs e)
        {
            int preferredRegion = WcR2Config.Default.PreferredClientRegion;
            string ngmProtocol = "ngm";
            string gameCode = "16785939@bb01";
            switch (preferredRegion)
            {
                default:
                    break;
                case 1:
                    gameCode = "589825";
                    break;
                case 2:
                    gameCode = "589826";
                    break;
                case 3:
                    ngmProtocol = "msul";
                    gameCode = "106690@d811";
                    break;
                case 4:
                    ngmProtocol = "nxl";
                    gameCode = "10100";
                    break;
                case 5:
                    ngmProtocol = "nxl";
                    gameCode = "59822";
                    break;
                case 6:
                    ngmProtocol = "nxl";
                    gameCode = "40600";
                    break;
            }

            if (!IsUriSchemeRegistered(ngmProtocol))
            {
                ngmInstallPrompt(ngmProtocol);
                return;
            }
            else
            {
                try
                {
                    switch (preferredRegion)
                    {
                        case 0:
                        case 1:
                        case 2:
                        case 3:
#if NET6_0_OR_GREATER
                    Process.Start(new ProcessStartInfo
                    {
                        UseShellExecute = true,
                        FileName = ngmProtocol + "://launch/ -mode:launch -game:'" + gameCode + "'",
                    });
#else
                            Process.Start(ngmProtocol + "://launch/ -mode:launch -game:'" + gameCode + "'");
#endif
                            break;
                        case 4:
                        case 5:

#if NET6_0_OR_GREATER
                    Process.Start(new ProcessStartInfo
                    {
                        UseShellExecute = true,
                        FileName = ngmProtocol + "://games/" + gameCode + "?partnerkey=3267",
                    });
#else
                            Process.Start(ngmProtocol + "://games/" + gameCode + "?partnerkey=3267");
#endif
                            break;
                        default:
                            MessageBoxEx.Show(this, "Not implemented", "注意");
                            break;
                    }
                }
                catch
                {
                    ngmInstallPrompt(ngmProtocol);
                }
            }
            return;
        }

        private void buttonItemJMS_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            WcR2Config.Default.PreferredClientRegion = 0;
            this.buttonItemJMS.Checked = true;
            this.buttonItemKMS.Checked = false;
            this.buttonItemKMST.Checked = false;
            this.buttonItemMSN.Checked = false;
            this.buttonItemGMS.Checked = false;
            this.buttonItemGMSC.Checked = false;
            this.buttonItemGMSPTS.Checked = false;
            this.buttonItemCMS.Checked = false;
            ConfigManager.Save();
        }

        private void buttonItemKMS_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            WcR2Config.Default.PreferredClientRegion = 1;
            this.buttonItemJMS.Checked = false;
            this.buttonItemKMS.Checked = true;
            this.buttonItemKMST.Checked = false;
            this.buttonItemMSN.Checked = false;
            this.buttonItemGMS.Checked = false;
            this.buttonItemGMSC.Checked = false;
            this.buttonItemGMSPTS.Checked = false;
            this.buttonItemCMS.Checked = false;
            ConfigManager.Save();
        }

        private void buttonItemKMST_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            WcR2Config.Default.PreferredClientRegion = 2;
            this.buttonItemJMS.Checked = false;
            this.buttonItemKMS.Checked = false;
            this.buttonItemKMST.Checked = true;
            this.buttonItemMSN.Checked = false;
            this.buttonItemGMS.Checked = false;
            this.buttonItemGMSC.Checked = false;
            this.buttonItemGMSPTS.Checked = false;
            this.buttonItemCMS.Checked = false;
            ConfigManager.Save();
        }

        private void buttonItemMSN_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            WcR2Config.Default.PreferredClientRegion = 3;
            this.buttonItemJMS.Checked = false;
            this.buttonItemKMS.Checked = false;
            this.buttonItemKMST.Checked = false;
            this.buttonItemMSN.Checked = true;
            this.buttonItemGMS.Checked = false;
            this.buttonItemGMSC.Checked = false;
            this.buttonItemGMSPTS.Checked = false;
            this.buttonItemCMS.Checked = false;
            ConfigManager.Save();
        }

        private void buttonItemGMS_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            WcR2Config.Default.PreferredClientRegion = 4;
            this.buttonItemJMS.Checked = false;
            this.buttonItemKMS.Checked = false;
            this.buttonItemKMST.Checked = false;
            this.buttonItemMSN.Checked = false;
            this.buttonItemGMS.Checked = true;
            this.buttonItemGMSC.Checked = false;
            this.buttonItemGMSPTS.Checked = false;
            this.buttonItemCMS.Checked = false;
            ConfigManager.Save();
        }

        private void buttonItemGMSC_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            WcR2Config.Default.PreferredClientRegion = 5;
            this.buttonItemJMS.Checked = false;
            this.buttonItemKMS.Checked = false;
            this.buttonItemKMST.Checked = false;
            this.buttonItemMSN.Checked = false;
            this.buttonItemGMS.Checked = false;
            this.buttonItemGMSC.Checked = true;
            this.buttonItemGMSPTS.Checked = false;
            this.buttonItemCMS.Checked = false;
            ConfigManager.Save();
        }

        private void buttonItemGMSPTS_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            WcR2Config.Default.PreferredClientRegion = 6;
            this.buttonItemJMS.Checked = false;
            this.buttonItemKMS.Checked = false;
            this.buttonItemKMST.Checked = false;
            this.buttonItemMSN.Checked = false;
            this.buttonItemGMS.Checked = false;
            this.buttonItemGMSC.Checked = false;
            this.buttonItemGMSPTS.Checked = true;
            this.buttonItemCMS.Checked = false;
            ConfigManager.Save();
        }

        private void buttonItemCMS_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            WcR2Config.Default.PreferredClientRegion = 7;
            this.buttonItemJMS.Checked = false;
            this.buttonItemKMS.Checked = false;
            this.buttonItemKMST.Checked = false;
            this.buttonItemMSN.Checked = false;
            this.buttonItemGMS.Checked = false;
            this.buttonItemGMSC.Checked = false;
            this.buttonItemGMSPTS.Checked = false;
            this.buttonItemCMS.Checked = true;
            ConfigManager.Save();
        }

        private void ngmInstallPrompt(string protocol)
        {
            if (string.IsNullOrEmpty(protocol))
            {
                protocol = "ngm";
            }
            string message = "";
            string url = "";
            switch (protocol)
            {
                default:
                case "ngm":
                    message = "ゲームをダウンロードまたは起動するには Nexon Game Manager が必要ですが、\r\nインストールされていないようです。\r\n\r\nダウンロードしてインストールしますか?";
                    url = "https://platform.nexon.com/NGM/Bin/Install_NGM.exe";
                    break;
                case "msul":
                    message = "ゲームをダウンロードまたは起動するには Nexpace Game Manager が必要ですが、\r\nインストールされていないようです。\r\n\r\nダウンロードしてインストールしますか?";
                    url = "https://static.msu.io/ngm/Bin/Install_NGM.exe";
                    break;
                case "gamania":
                    message = "ゲームをダウンロードまたは起動するには Gamania Games Manager が必要ですが、\r\nインストールされていないようです。\r\n\r\nダウンロードしてインストールしますか?";
                    url = "https://tw.beanfun.com/ggm/index.html";
                    break;
                case "nxl":
                    message = "ゲームをダウンロードまたは起動するには Nexon Launcher が必要ですが、\r\nインストールされていないようです。\r\n\r\nダウンロードしてインストールしますか?";
                    url = "https://download.nxfs.nexon.com/download-launcher?file=NexonLauncherSetup.exe";
                    break;
            }
            DialogResult ngmresult = MessageBoxEx.Show(message, "確認", MessageBoxButtons.YesNo);
            if (ngmresult == DialogResult.Yes)
            {
#if NET6_0_OR_GREATER
                Process.Start(new ProcessStartInfo
                {
                    UseShellExecute = true,
                    FileName = url,
                });
#else
                Process.Start(url);
                #endif
            }
        }
        #endregion

        #region soundPlayer相关事件
        private void preLoadSound(Wz_Sound sound, string soundName)
        {
            byte[] data;
            try
            {
                data = sound.ExtractSound();
            }
            catch (WzComparerR2.UnityLib.Unity.UnityException ex)
            {
                // 対応していないサウンド（未知の FMOD Vorbis setup など）はクラッシュさせず案内に留める。
                MessageBoxEx.Show(this,
                    "このサウンドは再生できません。\r\n" + ex.Message,
                    LocalizedString_JP.COMMON_ERROR);
                return;
            }
            if (data == null || data.Length <= 0)
            {
                return;
            }
            soundPlayer.PreLoad(data);
            labelItemSoundTitle.Text = soundName;

            switch (sound.SoundType)
            {
                case Wz_SoundType.Mp3: soundName += ".mp3"; break;
                case Wz_SoundType.Pcm: soundName += ".wav"; break;
                case Wz_SoundType.Ogg: soundName += ".ogg"; break;
            }
            soundPlayer.PlayingSoundName = soundName;
            labelItemSoundTitle.Tooltip = soundName;
        }

        private void sliderItemSoundTime_ValueChanged(object sender, EventArgs e)
        {
            if (!timerChangeValue)
                soundPlayer.SoundPosition = sliderItemSoundTime.Value;
        }

        private void sliderItemSoundVol_ValueChanged(object sender, EventArgs e)
        {
            soundPlayer.Volume = sliderItemSoundVol.Value;
        }

        private void buttonItemLoadSound_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                List<string> supportExt = new List<string>();
                supportExt.Add("オーディオファイル (*.mp3;*.ogg;*.wav)|*.mp3;*.ogg;*.wav");
                foreach (string ext in this.soundPlayer.GetPluginSupportedExt())
                {
                    supportExt.Add(ext);
                }
                supportExt.Add("すべてのファイル (*.*)|*.*");

                dlg.Title = "オーディオファイルを選択";
                dlg.Filter = string.Join("|", supportExt.ToArray());
                dlg.Multiselect = false;

                if (DialogResult.OK == dlg.ShowDialog())
                {
                    loadCostumSoundFile(dlg.FileName);
                }
            }
        }

        private void buttonItemSoundPlay_Click(object sender, EventArgs e)
        {
            if (soundPlayer.State == PlayState.Playing)
            {
                soundPlayer.Pause();
                buttonItemSoundPlay.Image = WzComparerR2.Properties.Resources.Play;
                //buttonItemSoundPlay.Text = " Play";
            }
            else if (soundPlayer.State == PlayState.Paused)
            {
                soundPlayer.Resume();
                //buttonItemSoundPlay.Text = "Pause";
                buttonItemSoundPlay.Image = WzComparerR2.Properties.Resources.Pause;
            }
            else
            {
                soundPlayer.Play();
                //buttonItemSoundPlay.Text = "Pause";
                buttonItemSoundPlay.Image = WzComparerR2.Properties.Resources.Pause;
            }
        }

        private void buttonItemSoundStop_Click(object sender, EventArgs e)
        {
            soundPlayer.Stop();
            //buttonItemSoundPlay.Text = " Play";
            buttonItemSoundPlay.Image = WzComparerR2.Properties.Resources.Play;
        }

        private void buttonItemSoundSave_Click(object sender, EventArgs e)
        {
            byte[] data = soundPlayer.Data;
            if (data == null)
                return;

            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.AddExtension = true;
                dlg.Title = "名前を付けて保存";
                dlg.Filter = "MP3 (*.mp3)|*.mp3|WAV File (*.wav)|*.wav|OGG File (*.ogg)|*.ogg|すべてのファイル (*.*)|*.*";
                dlg.AddExtension = false;
                dlg.FileName = soundPlayer.PlayingSoundName;
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    FileStream fs = null;
                    try
                    {
                        fs = new FileStream(dlg.FileName, FileMode.Create);
                        fs.Write(data, 0, data.Length);

                        MessageBoxEx.Show("ファイルを保存しました。");
                    }
                    catch (Exception ex)
                    {
                        MessageBoxEx.Show("ファイルの保存に失敗しました。\r\n\r\n" + ex.ToString(), LocalizedString_JP.COMMON_ERROR);
                    }
                    finally
                    {
                        if (fs != null)
                        {
                            fs.Close();
                        }
                    }
                }
            }
        }

        private void checkBoxItemSoundLoop_CheckedChanged(object sender, CheckBoxChangeEventArgs e)
        {
            soundPlayer.Loop = checkBoxItemSoundLoop.Checked;
        }

        private void soundTimer_Elapsed(object sender, System.Timers.ElapsedEventArgs e)
        {
            TimeSpan currentTime = TimeSpan.FromSeconds(soundPlayer.SoundPosition);
            TimeSpan totalTime = TimeSpan.FromSeconds(soundPlayer.SoundLength);
            labelItemSoundTime.Text = string.Format("{0:d2}:{1:d2}:{2:d2}.{3:d3} / {4:d2}:{5:d2}:{6:d2}.{7:d3}",
                currentTime.Hours, currentTime.Minutes, currentTime.Seconds, currentTime.Milliseconds,
                totalTime.Hours, totalTime.Minutes, totalTime.Seconds, totalTime.Milliseconds);
            timerChangeValue = true;
            sliderItemSoundTime.Maximum = (int)totalTime.TotalSeconds;
            sliderItemSoundTime.Value = (int)currentTime.TotalSeconds;
            timerChangeValue = false;
        }

        private void ribbonBar3_DragEnter(object sender, DragEventArgs e)
        {
            string[] types = e.Data.GetFormats();
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Move;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        }

        private void ribbonBar3_DragDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                loadCostumSoundFile(files[0]);
            }
        }

        private void loadCostumSoundFile(string fileName)
        {
            CustomSoundFile soundFile = new CustomSoundFile(fileName, 0, (int)(new FileInfo(fileName).Length));
            soundPlayer.PreLoad(soundFile);
            soundPlayer.PlayingSoundName = Path.GetFileName(fileName);
            labelItemSoundTitle.Text = "(外部ファイル) " + soundPlayer.PlayingSoundName;
            labelItemSoundTitle.Tooltip = fileName;
        }
        #endregion

        #region contextMenuStrip2
        private void tsmi2SaveAs_Click(object sender, EventArgs e)
        {
            object item = advTree3.SelectedNode?.AsWzNode()?.Value;

            if (item == null)
                return;

            if (item is string str)
            {
                SaveFileDialog dlg = new SaveFileDialog();
                dlg.FileName = advTree3.SelectedNode.Text;
                if (!dlg.FileName.Contains("."))
                {
                    dlg.FileName += ".txt";
                }
                dlg.Filter = "すべてのファイル (*.*)|*.*";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        File.WriteAllText(dlg.FileName, str);
                        this.labelItemStatus.Text = "Saved";
                    }
                    catch (Exception ex)
                    {
                        MessageBoxEx.Show("Failed to save\r\n" + ex.ToString(), LocalizedString_JP.COMMON_ERROR);
                    }
                }
            }
            else if (item is IMapleStoryBlob blob)
            {
                SaveFileDialog dlg = new SaveFileDialog();
                dlg.FileName = advTree3.SelectedNode.Text;
                if (!dlg.FileName.Contains(".") && blob is Wz_Sound wzSound)
                {
                    switch (wzSound.SoundType)
                    {
                        case Wz_SoundType.Mp3: dlg.FileName += ".mp3"; break;
                        case Wz_SoundType.Pcm: dlg.FileName += ".pcm"; break;
                        case Wz_SoundType.Ogg: dlg.FileName += ".ogg"; break;
                    }
                }
                dlg.Filter = "すべてのファイル (*.*)|*.*";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        byte[] data = new byte[blob.Length];
                        blob.CopyTo(data, 0);
                        using (var f = File.Create(dlg.FileName))
                        {
                            f.Write(data, 0, data.Length);
                            f.Flush();
                        }
                        this.labelItemStatus.Text = "ファイルを保存しました";
                    }
                    catch (Exception ex)
                    {
                        MessageBoxEx.Show("保存に失敗しました\r\n" + ex.ToString(), LocalizedString_JP.COMMON_ERROR);
                    }
                }
            }
            else if (item is Wz_RawData rawData)
            {
                SaveFileDialog dlg = new SaveFileDialog();
                dlg.FileName = advTree3.SelectedNode.Text;
                dlg.Filter = "すべてのファイル (*.*)|*.*";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        using (var f = File.Create(dlg.FileName))
                        {
                            rawData.WzFile.FileStream.Seek(rawData.Offset, SeekOrigin.Begin);
                            byte[] buffer = new byte[4096];
                            int bytes = rawData.Length;
                            while (bytes > 0)
                            {
                                int count = rawData.WzFile.FileStream.Read(buffer, 0, Math.Min(buffer.Length, bytes));
                                if (count > 0)
                                {
                                    f.Write(buffer, 0, count);
                                    bytes -= count;
                                }
                                else
                                {
                                    break;
                                }
                            }
                        }
                        this.labelItemStatus.Text = "ファイルを保存しました";
                    }
                    catch (Exception ex)
                    {
                        MessageBoxEx.Show("保存に失敗しました\r\n" + ex.ToString(), LocalizedString_JP.COMMON_ERROR);
                    }
                }
            }
            else if (item is Wz_Png png)
            {
                SaveFileDialog dlg = new SaveFileDialog();
                dlg.Title = "Canvasの元データを保存";
                dlg.FileName = advTree3.SelectedNode.Text + ".bin";
                dlg.Filter = "*.*|*.*";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        using (var dataReader = png.UnsafeOpenRead())
                        using (var outputFile = dlg.OpenFile())
                        {
                            dataReader.CopyTo(outputFile);
                        }
                        this.labelItemStatus.Text = "ファイルを保存しました";
                    }
                    catch (Exception ex)
                    {
                        MessageBoxEx.Show("保存に失敗しました\r\n" + ex.ToString(), LocalizedString_JP.COMMON_ERROR);
                    }
                }
            }
        }

        private void tsmi2HandleUol_Click(object sender, EventArgs e)
        {
            Wz_Uol uol = advTree3.SelectedNode?.AsWzNode()?.Value as Wz_Uol;
            if (uol == null)
            {
                labelItemStatus.Text = "UOLノードが選択されていません。";
                return;
            }

            Node uolNode = handleUol(advTree3.SelectedNode, uol.Uol);
            if (uolNode == null)
            {
                labelItemStatus.Text = "対象のUOLノードが見つかりませんでした。";
                return;
            }
            else
            {
                advTree3.SelectedNode = uolNode;
            }
        }

        private void tsmi2ExpandAll_Click(object sender, EventArgs e)
        {
            if (advTree3.SelectedNode == null)
                return;
            advTree3.BeginUpdate();
            advTree3.SelectedNode.ExpandAll();
            advTree3.SelectedNode.Expand();
            advTree3.EndUpdate();
        }

        private void tsmi2CollapseAll_Click(object sender, EventArgs e)
        {
            if (advTree3.SelectedNode == null)
                return;
            advTree3.BeginUpdate();
            advTree3.SelectedNode.Collapse();
            advTree3.SelectedNode.CollapseAll();
            advTree3.EndUpdate();
        }

        private void tsmi2ExpandLevel_Click(object sender, EventArgs e)
        {
            if (advTree3.SelectedNode == null)
                return;

            advTree3.BeginUpdate();
            foreach (Node node in getEqualLevelNode(advTree3.SelectedNode))
            {
                node.Expand();
            }
            advTree3.EndUpdate();
        }

        private void tsmi2CollapseLevel_Click(object sender, EventArgs e)
        {
            if (advTree3.SelectedNode == null)
                return;

            advTree3.BeginUpdate();
            foreach (Node node in getEqualLevelNode(advTree3.SelectedNode))
            {
                node.Collapse();
            }
            advTree3.EndUpdate();
        }

        private IEnumerable<Node> getEqualLevelNode(Node currentNode)
        {
            if (currentNode == null)
                yield break;
            int level = currentNode.Level;
            Node parent = currentNode;
            while (parent != null && parent.Parent != null)
            {
                parent = parent.Parent;
            }
            Queue<Node> nodeList = new Queue<Node>();
            nodeList.Enqueue(parent);
            for (int i = 0; i < level; i++)
            {
                int count = nodeList.Count;
                for (int j = 0; j < count; j++)
                {
                    Node node = nodeList.Dequeue();
                    foreach (Node child in node.Nodes)
                        nodeList.Enqueue(child);
                }
            }

            while (nodeList.Count > 0)
            {
                yield return nodeList.Dequeue();
            }
        }

        private void tsmi2ExpandType_Click(object sender, EventArgs e)
        {
            if (advTree3.SelectedNode == null)
                return;

            advTree3.BeginUpdate();
            foreach (Node node in getEqualTypeNode(advTree3.SelectedNode))
            {
                node.Expand();
            }
            advTree3.EndUpdate();
        }

        private void tsmi2CollapseType_Click(object sender, EventArgs e)
        {
            if (advTree3.SelectedNode == null)
                return;

            advTree3.BeginUpdate();
            foreach (Node node in getEqualTypeNode(advTree3.SelectedNode))
            {
                node.Collapse();
            }
            advTree3.EndUpdate();
        }

        private IEnumerable<Node> getEqualTypeNode(Node currentNode)
        {
            if (currentNode == null)
                yield break;
            Type type = currentNode.AsWzNode()?.Value?.GetType();
            Node parent = currentNode;
            while (parent != null && parent.Parent != null)
            {
                parent = parent.Parent;
            }
            Queue<Node> nodeList = new Queue<Node>();
            nodeList.Enqueue(parent);
            while (nodeList.Count > 0)
            {
                int count = nodeList.Count;
                for (int i = 0; i < count; i++)
                {
                    Node node = nodeList.Dequeue();
                    if (node.AsWzNode()?.Value?.GetType() == type)
                    {
                        yield return node;
                    }
                    foreach (Node child in node.Nodes)
                        nodeList.Enqueue(child);
                }
            }
        }

        private void tsmi2Prev_Click(object sender, EventArgs e)
        {
            if (historyNodeList.PrevCount > 0)
            {
                historySelecting = true;
                advTree3.SelectedNode = historyNodeList.MovePrev();
            }
        }

        private void tsmi2Next_Click(object sender, EventArgs e)
        {
            if (historyNodeList.NextCount > 0)
            {
                historySelecting = true;
                advTree3.SelectedNode = historyNodeList.MoveNext();
            }
        }

        private void tsmi2CopyFullPath_Click(object sender, EventArgs e)
        {
            var selectedWzNode = advTree3.SelectedNode.AsWzNode();
            if (selectedWzNode != null)
            {
                string fullPath = selectedWzNode.FullPathToFile.Replace('\\', '/');
                Clipboard.SetText(fullPath);
                ToastNotification.Show(this, "現在選択されているノードの完全なパスがコピーされました。", 1000, eToastPosition.TopCenter);
            }
        }

        private void contextMenuStrip2_Opening(object sender, CancelEventArgs e)
        {
            var node = advTree3.SelectedNode.AsWzNode();
            tsmi2SaveAs.Visible = false;
            tsmi2HandleUol.Visible = false;
            if (node != null)
            {
                if (node.Value is Wz_Sound || node.Value is Wz_Png || node.Value is string || node.Value is Wz_RawData || node.Value is Wz_Video)
                {
                    tsmi2SaveAs.Visible = true;
                    tsmi2SaveAs.Enabled = true;
                }
                else if (node.Value is Wz_Uol)
                {
                    tsmi2HandleUol.Visible = true;
                }
                else
                {
                    tsmi2SaveAs.Visible = true;
                    tsmi2SaveAs.Enabled = false;
                }
            }
        }
        #endregion

        #region charaSim相关
        private void buttonItemQuickView_Click(object sender, EventArgs e)
        {
            quickView();
        }

        private void advTree1_AfterNodeSelect_2(object sender, AdvTreeNodeEventArgs e)
        {
            lastSelectedTree = advTree1;
            if (buttonItemAutoQuickView.Checked)
            {
                quickView(advTree1.SelectedNode);
            }
        }

        private void advTree2_AfterNodeSelect_2(object sender, AdvTreeNodeEventArgs e)
        {
            lastSelectedTree = advTree2;
            if (buttonItemAutoQuickView.Checked)
            {
                quickView(advTree2.SelectedNode);
            }
        }

        private void quickView()
        {
            if (lastSelectedTree != null)
            {
                quickView(lastSelectedTree.SelectedNode);
            }
        }

        private void quickView(Node node)
        {
            Wz_Node selectedNode = node.AsWzNode();
            if (selectedNode == null)
            {
                return;
            }

            Wz_Image image;

            UnityWzImage unityImage = FindUnityWzImage(selectedNode);
            if (unityImage != null)
            {
                this.quickViewUnity(selectedNode, unityImage);
                return;
            }

            if (IsUnityNode(selectedNode))
            {
                // Unity アセット（サウンド img／JSON／sprite／ディレクトリ）には Wz_File がありません。
                // 対応する tooltip がない場合は現状を維持します。
                return;
            }

            Wz_File wzf = selectedNode.GetNodeWzFile();
            if (wzf == null)
            {
                if (this.openedWz == null || this.openedWz.Count == 0)
                {
                    // Unity データセットのノード（Wz_File を持たない）や、
                    // 比較で切り離された内容ノード。ツールチップ未対応の場合は現状を維持します。
                    return;
                }
                labelItemStatus.Text = "ノードが属するWZファイルが見つかりません。";
                return;
            }

            if (!this.stringLinker.HasValues)
            {
                this.LoadStringLinker();
            }

            object obj = null;
            string fileName = null;

            StringResult sr = new StringResult();
            string altAutoDesc = null;
            var wzfType = wzf.Type; // temp workaround
            // Clear previous record
            tooltipQuickView.NodeName = string.Empty;
            tooltipQuickView.NodeID = 0;
            tooltipQuickView.Desc = string.Empty;
            tooltipQuickView.Pdesc = string.Empty;
            tooltipQuickView.AutoDesc = string.Empty;
            tooltipQuickView.Hdesc = string.Empty;
            tooltipQuickView.DescLeftAlign = string.Empty;
            // temp workaround start
            if (wzfType == Wz_Type.Unknown)
            {
                string[] path = selectedNode.FullPathToFile.Split('\\');
                wzfType = ParseWzTypeManually(path[0]);
            }
            // temp workaround end
            switch (wzfType)
            {
                case Wz_Type.Character:
                    if (!selectedNode.FullPathToFile.Contains(".img")) return;
                    string[] characterNodePath = selectedNode.FullPathToFile.Split('\\');
                    string characterImgStr = characterNodePath.LastOrDefault(part => part.EndsWith(".img")).Replace(".img", String.Empty);
                    if (!Int64.TryParse(characterImgStr, out _)) return; // Ignore Non-numeral img to prevent Auto Preview crash
                    if ((image = selectedNode.GetValue<Wz_Image>()) == null || !image.TryExtract())
                        return;
                    CharaSimLoader.LoadSetItemsIfEmpty();
                    CharaSimLoader.LoadAstraSubWeaponsIfEmpty();
                    CharaSimLoader.LoadExclusiveEquipsIfEmpty();
                    CharaSimLoader.LoadExclusiveEquipsIfEmpty();
                    CharaSimLoader.LoadCommoditiesIfEmpty();
                    CharaSimLoader.LoadMsnMintableItemListIfEmpty();
                    CharaSimLoader.LoadGmsTucBlacklistItemsIfEmpty();
                    if (CharaSimConfig.Default.Misc.LocatePetEquip) CharaSimLoader.LoadPetEquipInfoIfEmpty();
                    if (characterNodePath.Contains("Familiar"))
                    {
                        var familiar = Familiar.CreateFromNode(image.Node, PluginManager.FindWz);
                        obj = familiar;
                        if (stringLinker == null || !stringLinker.StringMob.TryGetValue(familiar.MobID, out sr))
                        {
                            sr = new StringResult();
                            sr.Name = "未知のファミリア";
                        }
                        if (familiar != null)
                        {
                            fileName = "familiar_" + familiar.FamiliarID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png";
                            tooltipQuickView.NodeID = familiar.FamiliarID;
                        }
                    }
                    else
                    {
                        var gear = Gear.CreateFromNode(image.Node, PluginManager.FindWz);
                        obj = gear;
                        if (stringLinker == null || !stringLinker.StringEqp.TryGetValue(gear.ItemID, out sr))
                        {
                            sr = new StringResult();
                            sr.Name = "未知の装備";
                        }
                        if (gear != null)
                        {
                            fileName = "eqp_" + gear.ItemID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png";
                            tooltipQuickView.NodeID = gear.ItemID;
                        }
                    }
                    break;
                case Wz_Type.Item:
                    CharaSimLoader.LoadCommoditiesIfEmpty();
                    CharaSimLoader.LoadMsnMintableItemListIfEmpty();
                    if (CharaSimConfig.Default.Misc.LocatePetEquip) CharaSimLoader.LoadPetEquipInfoIfEmpty();
                    Wz_Node itemNode = selectedNode;
                    if (Regex.IsMatch(itemNode.FullPathToFile, @"^Item\\(Cash|Consume|Etc|Install|Cash)\\\d{4,6}.img\\\d+$") || Regex.IsMatch(itemNode.FullPathToFile, @"^Item\\Special\\0910.img\\\d+$"))
                    {
                        var item = Item.CreateFromNode(itemNode, PluginManager.FindWz);
                        obj = item;
                        if (stringLinker == null || !stringLinker.StringItem.TryGetValue(item.ItemID, out sr))
                        {
                            sr = new StringResult();
                            sr.Name = "未知のアイテム";
                        }
                        if (item != null)
                        {
                            fileName = "item_" + item.ItemID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png";
                            tooltipQuickView.NodeID = item.ItemID;
                        }
                    }
                    else if (Regex.IsMatch(itemNode.FullPathToFile, @"^Item\\Pet\\\d{7}.img"))
                    {
                        if (CharaSimLoader.LoadedSetItems.Count == 0) //宠物 预读套装
                        {
                            CharaSimLoader.LoadSetItemsIfEmpty();
                        }
                        if ((image = selectedNode.GetValue<Wz_Image>()) == null || !image.TryExtract())
                            return;
                        var item = Item.CreateFromNode(image.Node, PluginManager.FindWz);
                        obj = item;
                        if (stringLinker == null || !stringLinker.StringItem.TryGetValue(item.ItemID, out sr))
                        {
                            sr = new StringResult();
                            sr.Name = "未知のペット";
                        }
                        if (item != null)
                        {
                            fileName = "pet_" + item.ItemID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png";
                            tooltipQuickView.NodeID = item.ItemID;
                        }
                    }

                    break;
                case Wz_Type.Skill:
                    Wz_Node skillNode = selectedNode;
                    //模式路径分析
                    if (Regex.IsMatch(skillNode.FullPathToFile, @"^Skill\d*\\Recipe_\d+.img\\\d+$"))
                    {
                        Recipe recipe = Recipe.CreateFromNode(skillNode);
                        obj = recipe;
                        if (stringLinker == null || !stringLinker.StringSkill.TryGetValue(recipe.RecipeID, out sr))
                        {
                            sr = new StringResultSkill();
                            sr.Name = "未知のレシピ";
                        }
                        if (recipe != null)
                        {
                            fileName = "recipe_" + recipe.RecipeID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png";
                            tooltipQuickView.NodeID = recipe.RecipeID;
                        }
                    }
                    else if (Regex.IsMatch(skillNode.FullPathToFile, @"^Skill\d*\\\d+.img\\skill\\\d+$"))
                    {
                        Skill skill = Skill.CreateFromNode(skillNode, PluginManager.FindWz, PluginManager.FindWz);
                        if (stringLinker == null || !stringLinker.StringSkill.TryGetValue(skill.SkillID, out sr))
                        {
                            sr = new StringResultSkill();
                            sr.Name = "未知のスキル";
                        }
                        if (skill != null)
                        {
                            switch (this.skillDefaultLevel)
                            {
                                case DefaultLevel.Level0: skill.Level = 0; break;
                                case DefaultLevel.Level1: skill.Level = 1; break;
                                case DefaultLevel.LevelMax: skill.Level = skill.MaxLevel; break;
                                case DefaultLevel.LevelMaxWithCO: skill.Level = skill.MaxLevel + 2; break;
                            }
                            obj = skill;
                            fileName = "skill_" + skill.SkillID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png";
                            tooltipQuickView.NodeID = skill.SkillID;
                        }
                    }
                    else if (Regex.IsMatch(skillNode.FullPathToFile, @"^Skill\\Roguelike\\.+\\(\d+)\.img$"))
                    {
                        if ((image = skillNode.GetValue<Wz_Image>()) == null || !image.TryExtract())
                            return;
                        Skill skill = Skill.CreateFromNode(image.Node, PluginManager.FindWz, PluginManager.FindWz);
                        if (stringLinker == null || !stringLinker.StringRoguelikeSkill.TryGetValue(skill.SkillID, out sr))
                        {
                            sr = new StringResultSkill();
                            sr.Name = "未知のスキル";
                        }
                        if (skill != null)
                        {
                            switch (this.skillDefaultLevel)
                            {
                                case DefaultLevel.Level0: skill.Level = 0; break;
                                case DefaultLevel.Level1: skill.Level = 1; break;
                                case DefaultLevel.LevelMax: skill.Level = skill.MaxLevel; break;
                                case DefaultLevel.LevelMaxWithCO: skill.Level = skill.MaxLevel + 2; break;
                            }
                            obj = skill;
                            fileName = "skill_" + skill.SkillID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png";
                            tooltipQuickView.NodeID = skill.SkillID;
                        }
                    }
                    break;

                case Wz_Type.Map:
                    if ((image = selectedNode.GetValue<Wz_Image>()) == null || !image.TryExtract())
                        return;
                    if (!image.Node.FullPathToFile.StartsWith("Map\\Map\\Map")) return; // Ignore other assets to prevent Auto Preview crash
                    var map = Map.CreateFromNode(image.Node, PluginManager.FindWz);
                    obj = map;
                    if (stringLinker == null || !stringLinker.StringMap.TryGetValue(map.MapID, out sr))
                    {
                        sr = new StringResult();
                        sr.Name = "未知のマップ";
                    }
                    if (map != null)
                    {
                        fileName = "map_" + map.MapID + "_" + RemoveInvalidFileNameChars(sr.Name.Replace(" : ", ":")) + ".png";
                        tooltipQuickView.NodeID = map.MapID;
                    }
                    break;

                case Wz_Type.Mob:
                    if (!selectedNode.FullPathToFile.Contains(".img")) return;
                    string[] mobNodePath = selectedNode.FullPathToFile.Split('\\');
                    string mobImgStr = mobNodePath.LastOrDefault(part => part.EndsWith(".img")).Replace(".img", String.Empty);
                    if (!Int64.TryParse(mobImgStr, out _)) return; // Ignore Non-numeral img to prevent Auto Preview crash
                    if ((image = selectedNode.GetValue<Wz_Image>()) == null || !image.TryExtract())
                        return;
                    var mob = Mob.CreateFromNode(image.Node, PluginManager.FindWz);
                    obj = mob;
                    if (stringLinker == null || !stringLinker.StringMob.TryGetValue(mob.ID, out sr))
                    {
                        sr = new StringResult();
                        sr.Name = "未知のモンスター";
                    }
                    if (mob != null)
                    {
                        fileName = "mob_" + mob.ID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png";
                        tooltipQuickView.NodeID = mob.ID;
                    }
                    break;

                case Wz_Type.Npc:
                    if ((image = selectedNode.GetValue<Wz_Image>()) == null || !image.TryExtract())
                        return;
                    var npc = Npc.CreateFromNode(image.Node, PluginManager.FindWz, getSpineDefaultFunc: this.pictureBoxEx1.GetSpineDefault);
                    obj = npc;
                    if (stringLinker == null || !stringLinker.StringNpc.TryGetValue(npc.ID, out sr))
                    {
                        sr = new StringResult();
                        sr.Name = "未知のNPC";
                    }
                    if (npc != null)
                    {
                        fileName = "npc_" + npc.ID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png";
                        tooltipQuickView.NodeID = npc.ID;
                    }
                    break;

                case Wz_Type.Quest:
                    Quest quest = null;
                    if (!((image = selectedNode.GetValue<Wz_Image>()) == null || !image.TryExtract()))
                        quest = Quest.CreateFromNode(image.Node, PluginManager.FindWz, PluginManager.FindWz);
                    else if (quest == null)
                    {
                        Wz_Node questInfoNode = selectedNode;
                        var m = Regex.Match(questInfoNode.FullPathToFile, @"^Quest\\QuestInfo.img\\(\d+)$");
                        int questID = 0;
                        if (m.Success && Int32.TryParse(m.Result("$1"), out questID))
                        {
                            quest = Quest.CreateFromNode(questInfoNode, PluginManager.FindWz, PluginManager.FindWz, fromInfoNode: questID);
                        }
                    }
                    obj = quest;
                    if (quest != null)
                    {
                        tooltipQuickView.NodeName = quest.Name;
                        tooltipQuickView.Desc = string.Join("\r\n", quest.Desc);
                        tooltipQuickView.QuestLvmin = quest.Lvmin;
                        if (quest.Desc.Count() == 3)
                        {
                            tooltipQuickView.QuestAvailable = quest.Desc[0];
                            tooltipQuickView.QuestProgress = quest.Desc[1];
                            tooltipQuickView.QuestComplete = quest.Desc[2];
                        }
                        else
                        {
                            tooltipQuickView.QuestAvailable = "";
                            tooltipQuickView.QuestProgress = "";
                            tooltipQuickView.QuestComplete = "";
                        }
                        if (quest.Category.Count() == 2)
                        {
                            tooltipQuickView.QuestCategory = "" + quest.Category[0] + "-" + quest.Category[1];
                        }
                        else
                        {
                            tooltipQuickView.QuestCategory = "0-0";
                        }
                        tooltipQuickView.Pdesc = quest.DemandBase;
                        tooltipQuickView.Hdesc = quest.DemandSummary;
                        tooltipQuickView.AutoDesc = quest.PlaceSummary;
                        tooltipQuickView.DescLeftAlign = quest.Summary;
                        tooltipQuickView.NodeID = quest.ID;
                        fileName = "quest_" + quest.ID + "_" + RemoveInvalidFileNameChars(quest.Name) + ".png";
                        quest.State = tooltipQuickView.QuestRender.DefaultState;
                    }
                    break;

                case Wz_Type.Etc:
                    CharaSimLoader.LoadSetItemsIfEmpty();
                    Wz_Node setItemNode = selectedNode;
                    if (Regex.IsMatch(setItemNode.FullPathToFile, @"^Etc\\SetItemInfo.img\\-?\d+$"))
                    {
                        SetItem setItem;
                        if (!CharaSimLoader.LoadedSetItems.TryGetValue(Convert.ToInt32(selectedNode.Text), out setItem))
                            return;
                        obj = setItem;
                        if (stringLinker == null || !stringLinker.StringSetItem.TryGetValue(setItem.SetItemID, out sr))
                        {
                            sr = new StringResult();
                            sr.Name = "未知のセット";
                        }
                        if (setItem != null)
                        {
                            fileName = "set_" + setItem.SetItemID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png";
                            tooltipQuickView.NodeID = setItem.SetItemID;
                        }
                    }
                    else if (Regex.IsMatch(selectedNode.FullPathToFile, @"^Etc\\Achievement\\AchievementData\\(\d+).img$"))
                    {
                        if ((image = selectedNode.GetValue<Wz_Image>()) == null || !image.TryExtract())
                            return;
                        Achievement achievement = Achievement.CreateFromNode(image.Node, PluginManager.FindWz, PluginManager.FindWz);
                        if (stringLinker == null || !stringLinker.StringAchievement.TryGetValue(achievement.ID, out sr))
                        {
                            sr = new StringResult();
                            sr.Name = "未知の業績";
                        }
                        obj = achievement;
                        if (achievement != null)
                        {
                            fileName = "achievement_" + achievement.ID + "_" + sr.Name + ".png";
                            altAutoDesc = string.Join("\r\n", achievement.Missions);
                            tooltipQuickView.NodeID = achievement.ID;
                        }
                    }
                    else if (Regex.IsMatch(selectedNode.FullPathToFile, @"^Etc\\GuildCastle.img\\ResearchList\\(Guild|Personal)\\(\d+)$"))
                    {
                        Skill skill = Skill.CreateFromNode(selectedNode, PluginManager.FindWz, PluginManager.FindWz);
                        switch (skill.GuildCastleResearchType)
                        {
                            case 0:
                                if (stringLinker == null || !stringLinker.StringGuildCastleGuildResearch.TryGetValue(skill.SkillID, out sr))
                                {
                                    sr = new StringResultSkill();
                                    sr.Name = "未知の研究";
                                }
                                break;
                            case 1:
                                if (stringLinker == null || !stringLinker.StringGuildCastlePersonalResearch.TryGetValue(skill.SkillID, out sr))
                                {
                                    sr = new StringResultSkill();
                                    sr.Name = "未知の研究";
                                }
                                break;
                        }
                        if (skill != null)
                        {
                            switch (this.skillDefaultLevel)
                            {
                                case DefaultLevel.Level0: skill.Level = 0; break;
                                case DefaultLevel.Level1: skill.Level = 1; break;
                                case DefaultLevel.LevelMax: skill.Level = skill.MaxLevel; break;
                                case DefaultLevel.LevelMaxWithCO: skill.Level = skill.MaxLevel + 2; break;
                            }
                            obj = skill;
                            fileName = "guildresearch_" + skill.SkillID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png";
                            tooltipQuickView.NodeID = skill.SkillID;
                        }
                    }
                    break;
            }
            tooltipQuickView.TargetItem = obj;
            tooltipQuickView.ImageFileName = fileName;
            tooltipQuickView.IsUnityClient = false;
            tooltipQuickView.Refresh();
            tooltipQuickView.HideOnHover = false;
            if (tooltipQuickView.TargetItem != null) tooltipQuickView.Show();
            if (Translator.IsTranslateEnabled) tooltipQuickView.QuickRefresh();

            StringResult waSr = new StringResult();
            StringResult mbSr = new StringResult();
            StringBuilder npcQuoteSb = new StringBuilder();
            if (tooltipQuickView.TargetItem != null)
            {
                switch (tooltipQuickView.TargetItem)
                {
                    case Mob item:
                        if (CharaSimConfig.Default.Misc.EnableWorldArchive)
                        {
                            if (stringLinker == null || !stringLinker.StringWorldArchiveMob.TryGetValue(item.ID, out waSr))
                            {
                                waSr = new StringResult();
                            }
                        }
                        if (CharaSimConfig.Default.Mob.EnableMonsterBook)
                        {
                            if (stringLinker == null || !stringLinker.StringMonsterBook.TryGetValue(item.ID, out mbSr))
                            {
                                mbSr = new StringResult();
                            }
                        }
                        //item.Dispose();
                        break;
                    case Npc item:
                        if (CharaSimConfig.Default.Misc.EnableWorldArchive)
                        {
                            if (stringLinker == null || !stringLinker.StringWorldArchiveNpc.TryGetValue(item.ID, out waSr))
                            {
                                waSr = new StringResult();
                            }
                            if (CharaSimConfig.Default.Npc.ShowNpcQuotes)
                            {
                                NpcQuote quote = NpcQuote.CreateFromNode(PluginManager.FindWz($@"String\Npc.img\{item.ID}"), PluginManager.FindWz, stringLinker);
                                if (quote != null)
                                {
                                    foreach (var kvp in quote.NQuote)
                                        npcQuoteSb.AppendLine($"n{kvp.Key}: {kvp.Value}");
                                    foreach (var kvp in quote.FQuote)
                                        npcQuoteSb.AppendLine($"f{kvp.Key}: {kvp.Value}");
                                    foreach (var kvp in quote.WQuote)
                                        npcQuoteSb.AppendLine($"w{kvp.Key}: {kvp.Value}");
                                    foreach (var kvp in quote.DQuote)
                                        npcQuoteSb.AppendLine($"d{kvp.Key}: {kvp.Value}");
                                    foreach (var kvp in quote.SpecialQuote)
                                        npcQuoteSb.AppendLine($"s{kvp.Key}: {kvp.Value}");
                                }
                            }
                        }
                        //item.Dispose();
                        break;
                    case Quest item:
                        //item.Dispose();
                        break;
                }
                if (wzf.Type is not Wz_Type.Quest)
                {
                    tooltipQuickView.NodeName = sr.Name;
                    tooltipQuickView.Desc = sr.Desc ?? mbSr.Desc;
                    tooltipQuickView.Pdesc = sr.Pdesc ?? waSr.Desc;
                    tooltipQuickView.AutoDesc = altAutoDesc ?? sr.AutoDesc ?? npcQuoteSb.ToString();
                    tooltipQuickView.Hdesc = sr["h"];
                    tooltipQuickView.DescLeftAlign = sr["desc_leftalign"];
                }
            }
        }

        /// <summary>
        /// 上位へ辿ってノードが属する Unity WZJS img を求めます。Unity 以外のノードでは null。
        /// </summary>
        private static UnityWzImage FindUnityWzImage(Wz_Node node)
        {
           // img 内のノードは入れ子の Wz_ImageNode（Value は null）の下にあるため、
           // Value だけでなく GetNodeWzImage（Wz_ImageNode.Image を見る）でも判定する。
           return node == null ? null : node.GetNodeWzImage() as UnityWzImage;
        }

        /// <summary>
        /// Unity データセット由来のノードかどうか（Wz_File を持たないため、WZ のエラー表示を避けます）。
        /// </summary>
        private bool IsUnityNode(Wz_Node node)
        {
           if (node == null)
           {
               return false;
           }

           for (Wz_Node cursor = node; cursor != null; cursor = cursor.ParentNode)
           {
               if (cursor.Value is UnityAssetImage
                   || cursor.Value is UnityJsonAsset
                   || cursor.Value is UnityCanvas
                   || cursor.GetValue<Wz_Image>(null) is UnityAssetImage)
               {
                   return true;
               }
           }

           // ディレクトリノード: ルートノードが開いている Unity データセットと一致するか。
           if (this.openedUnitySources == null || this.openedUnitySources.Count == 0)
           {
               return false;
           }
           Wz_Node root = node;
           while (root.ParentNode != null)
           {
               root = root.ParentNode;
           }
           foreach (UnityAssetDocument document in this.openedUnitySources.Values)
           {
               if (ReferenceEquals(document.RootNode, root))
               {
                   return true;
               }
           }
           return false;
        }

        /// <summary>
        /// 選択ノードが img 内容ツリーの「img 直下」にある場合、その第 1 階層ノードを返します。
        /// img 自体や内容ツリーの外側を選んだ場合は null。
        /// </summary>
        private static Wz_Node GetUnityImageChildNode(Wz_Node node, Wz_Node imageContent)
        {
           if (node == null || imageContent == null)
           {
               return null;
           }

           Wz_Node result = null;
           for (Wz_Node cursor = node; cursor != null; cursor = cursor.ParentNode)
           {
               if (ReferenceEquals(cursor, imageContent))
               {
                   return result;
               }
               result = cursor;
           }
           return null;
        }

        /// <summary>
        /// Unity アセットのクイックプレビュー。アイテム（Item）、装備（Character）、モブ（Mob）
        /// と NPC（Npc）の分類。
        /// <para>
        /// Classic の Item アセットは従来の WZ と同じくグループ化されています: グループ img は
        /// <c>Item/Consume/0200</c> で、アイテム自体は img 内の子ノードです
        /// <c>0200/02000000</c>。そのため「親ノードがグループ img」のノードまで遡り、
        /// img のルートを直接使うのではなく、
        /// </para>
        /// <para>
        /// 装備 / モブ / NPC はすべて 1 id 1 img です（例: <c>Character/Cap/01002000</c>、
        /// <c>Mob/0100100</c>、<c>Npc/1010100</c>）。その img を選ぶと tooltip を表示します。
        /// </para>
        /// <para>その他の分類は未対応です。表示できない場合は何もせず、現在の tooltip を維持します。</para>
        /// </summary>
        private void quickViewUnity(Wz_Node selectedNode, UnityWzImage unityImage)
        {
            UnityStringCategory category = GetUnityImageCategory(unityImage.Name);
            if (category == UnityStringCategory.None)
            {
                // 未対応の分類では現在の tooltip を維持します。
                return;
            }

            if (category == UnityStringCategory.Item || category == UnityStringCategory.Equip)
            {
                // WZ のプレビューと同じ補助データ（セットアイテム、ポイントアイテムなど）を先に読み込みます。
                this.ensureUnityTooltipData();
            }

            if (category == UnityStringCategory.Skill)
            {
                // スキルは img 内の skill/<id> ノードです（例: Skill/100/skill/1001002）。
                this.quickViewUnitySkill(selectedNode);
                return;
            }

            if (category == UnityStringCategory.Quest)
            {
                // クエストは Quest/QuestInfo img 内の <id> ノードです。
                this.quickViewUnityQuest(selectedNode, unityImage);
                return;
            }

            if (category != UnityStringCategory.Item)
            {
                // img 自体がそのオブジェクトです。img 内のノードを選んだ場合も同じ tooltip を表示します（WZ と同じ挙動）。
                // advTree1 のノードはディレクトリ索引（サブツリーなし）なので、tooltip には展開後の WZJS 内容が必要です。
                Wz_Node imageNode;
                try
                {
                    imageNode = unityImage.GetRootedNode();
                }
                catch (Exception ex)
                {
                    labelItemStatus.Text = "ツールチップの生成に失敗しました：" + ex.Message;
                    return;
                }

                switch (category)
                {
                    case UnityStringCategory.Equip:
                        this.quickViewUnityGear(imageNode);
                        break;
                    case UnityStringCategory.Mob:
                        this.quickViewUnityMob(imageNode);
                        break;
                    case UnityStringCategory.Npc:
                        this.quickViewUnityNpc(imageNode);
                        break;
                    case UnityStringCategory.Map:
                        this.quickViewUnityMap(imageNode, unityImage);
                        break;
                }
                return;
            }

            // アイテムには 2 つの形があります: グループ img（Item/Consume/0200、アイテムは img 内の子ノード）と
            // 1 id 1 img（Item/Pet/5002584、img 自体がアイテム）。
            Wz_Node itemNode;
            if (selectedNode.Value is UnityWzImage && IsUnityPerItemImageKey(unityImage.Name))
            {
                try
                {
                    itemNode = unityImage.GetRootedNode();
                }
                catch (Exception ex)
                {
                    labelItemStatus.Text = "ツールチップの生成に失敗しました：" + ex.Message;
                    return;
                }
            }
            else
            {
                // アイテムノード = img 内容ツリー直下の <itemId> ノード。
                Wz_Node imageContent;
                try
                {
                    imageContent = unityImage.GetRootedNode();
                }
                catch (Exception ex)
                {
                    labelItemStatus.Text = "ツールチップの生成に失敗しました：" + ex.Message;
                    return;
                }

                itemNode = GetUnityImageChildNode(selectedNode, imageContent);
                int itemId;
                if (itemNode == null || !int.TryParse(itemNode.Text, out itemId))
                {
                    // グループ img やディレクトリ自体を選択した場合は表示できるアイテムがありません。
                    return;
                }
            }

            if (!this.stringLinker.HasValues)
            {
                this.LoadStringLinker();
            }

            Item item = null;
            StringResult sr = null;
            try
            {
                item = Item.CreateFromNode(itemNode, PluginManager.FindWz);
                if (item != null && (stringLinker == null
                    || !(stringLinker.StringItem.TryGetValue(item.ItemID, out sr)
                        || stringLinker.StringEqp.TryGetValue(item.ItemID, out sr))))
                {
                    sr = new StringResult();
                    sr.Name = "未知のアイテム";
                }
            }
            catch (Exception ex)
            {
                labelItemStatus.Text = "ツールチップの生成に失敗しました：" + ex.Message;
            }

            if (item == null)
            {
                return;
            }

            this.resetUnityTooltip();
            tooltipQuickView.NodeID = item.ItemID;
            this.applyUnityStringToTooltip(sr, null, null);
            this.showUnityTooltip(
                item, "item_" + item.ItemID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png");
        }

        /// <summary>
        /// Unity のクイックプレビューで tooltip を描く前に、WZ のプレビューと同じ補助データ
        /// （セットアイテム、セット効果のオプション、ポイントアイテムなど）を読み込みます。
        /// </summary>
        private void ensureUnityTooltipData()
        {
            CharaSimLoader.LoadSetItemsIfEmpty();
            CharaSimLoader.LoadAstraSubWeaponsIfEmpty();
            CharaSimLoader.LoadExclusiveEquipsIfEmpty();
            CharaSimLoader.LoadCommoditiesIfEmpty();
            CharaSimLoader.LoadMsnMintableItemListIfEmpty();
            CharaSimLoader.LoadGmsTucBlacklistItemsIfEmpty();
            if (CharaSimConfig.Default.Misc.LocatePetEquip)
            {
                CharaSimLoader.LoadPetEquipInfoIfEmpty();
            }
        }

        /// <summary>
        /// Item の img が「1 id 1 img」（<c>Item/Pet/5002584</c>）かどうかを判定します。
        /// グループ img（<c>Item/Consume/0200</c>）の末尾は 4 桁のグループ番号で、アイテム id ではありません。
        /// </summary>
        private static bool IsUnityPerItemImageKey(string imageName)
        {
            if (string.IsNullOrEmpty(imageName))
            {
                return false;
            }
            string[] keyParts = imageName.Split('/');
            if (keyParts.Length != 3 || !string.Equals(keyParts[0], "Item", StringComparison.Ordinal))
            {
                return false;
            }
            string id = keyParts[2];
            int ignore;
            return (id.Length == 7 || id.Length == 8) && int.TryParse(id, out ignore);
        }

        /// <summary>
        /// img 索引キーがどの分類に属するかを判定します（tooltip 用）:
        /// <c>Item/&lt;分類&gt;/&lt;グループ&gt;</c>、<c>Character/&lt;分類&gt;/&lt;8 桁 id&gt;</c>、
        /// <c>Mob/…/&lt;7 桁 id&gt;</c>、<c>Npc/&lt;7 桁 id&gt;</c>。
        /// </summary>
        private static UnityStringCategory GetUnityImageCategory(string imageName)
        {
            if (string.IsNullOrEmpty(imageName))
            {
                return UnityStringCategory.None;
            }
            string[] keyParts = imageName.Split('/');
            if (keyParts.Length < 2)
            {
                return UnityStringCategory.None;
            }

            int id;
            switch (keyParts[0])
            {
                case "Item":
                    // グループ img（Item/Consume/0200）では、アイテムが img 内の子ノードです。
                    return keyParts.Length >= 3 ? UnityStringCategory.Item : UnityStringCategory.None;
                case "Character":
                    // 1 id 1 img。Familiar は専用の tooltip があります。
                    return keyParts.Length == 3
                        && !string.Equals(keyParts[1], "Familiar", StringComparison.Ordinal)
                        && int.TryParse(keyParts[2], out id)
                        ? UnityStringCategory.Equip : UnityStringCategory.None;
                case "Mob":
                    return int.TryParse(keyParts[keyParts.Length - 1], out id)
                        ? UnityStringCategory.Mob : UnityStringCategory.None;
                case "Npc":
                    return int.TryParse(keyParts[keyParts.Length - 1], out id)
                        ? UnityStringCategory.Npc : UnityStringCategory.None;
                case "Skill":
                    // スキル img は Skill/<職業> で、スキル自体は img 内の skill/<id> ノードです。
                    return UnityStringCategory.Skill;
                case "Map":
                    // マップ img は Map/Map/Map<先頭桁>/<9 桁 id> です。
                    return keyParts.Length >= 4
                        && keyParts[keyParts.Length - 1].Length == 9
                        && int.TryParse(keyParts[keyParts.Length - 1], out id)
                        ? UnityStringCategory.Map : UnityStringCategory.None;
                case "Quest":
                    // クエスト img は Quest/QuestInfo で、クエスト自体は img 内の <id> ノードです。
                    return keyParts.Length == 2
                        && string.Equals(keyParts[1], "QuestInfo", StringComparison.OrdinalIgnoreCase)
                        ? UnityStringCategory.Quest : UnityStringCategory.None;
                default:
                    return UnityStringCategory.None;
            }
        }

        /// <summary>文字列テーブルの内容で tooltip のタイトルと説明欄を補います。</summary>
        private void applyUnityStringToTooltip(StringResult sr, StringResult monsterBook, StringResult worldArchive)
        {
            tooltipQuickView.NodeName = sr.Name;
            tooltipQuickView.Desc = sr.Desc ?? monsterBook?.Desc;
            tooltipQuickView.Pdesc = sr.Pdesc ?? worldArchive?.Desc;
            tooltipQuickView.AutoDesc = sr.AutoDesc;
            tooltipQuickView.Hdesc = sr["h"];
            tooltipQuickView.DescLeftAlign = sr["desc_leftalign"];
        }

        /// <summary>直前の Unity tooltip の内容をクリアします。</summary>
        private void resetUnityTooltip()
        {
            tooltipQuickView.TargetItem = null;
            tooltipQuickView.NodeName = string.Empty;
            tooltipQuickView.NodeID = 0;
            tooltipQuickView.Desc = string.Empty;
            tooltipQuickView.Pdesc = string.Empty;
            tooltipQuickView.AutoDesc = string.Empty;
            tooltipQuickView.Hdesc = string.Empty;
            tooltipQuickView.DescLeftAlign = string.Empty;
        }

        private void showUnityTooltip(object obj, string fileName)
        {
            tooltipQuickView.TargetItem = obj;
            tooltipQuickView.ImageFileName = fileName;
            tooltipQuickView.IsUnityClient = true;
            tooltipQuickView.Refresh();
            tooltipQuickView.HideOnHover = false;
            tooltipQuickView.Show();
            if (Translator.IsTranslateEnabled) tooltipQuickView.QuickRefresh();
        }

        /// <summary>
        /// Unity 装備（<c>Character/&lt;分類&gt;/&lt;8 桁 id&gt;</c>）のクイックプレビュー。
        /// </summary>
        private void quickViewUnityGear(Wz_Node imageNode)
        {
            if (!this.stringLinker.HasValues)
            {
                this.LoadStringLinker();
            }

            CharaSimLoader.LoadSetItemsIfEmpty();
            CharaSimLoader.LoadAstraSubWeaponsIfEmpty();
            CharaSimLoader.LoadExclusiveEquipsIfEmpty();
            CharaSimLoader.LoadCommoditiesIfEmpty();
            CharaSimLoader.LoadMsnMintableItemListIfEmpty();
            CharaSimLoader.LoadGmsTucBlacklistItemsIfEmpty();
            if (CharaSimConfig.Default.Misc.LocatePetEquip) CharaSimLoader.LoadPetEquipInfoIfEmpty();

            Gear gear = null;
            StringResult sr = null;
            try
            {
                gear = Gear.CreateFromNode(imageNode, PluginManager.FindWz);
                if (gear != null && stringLinker != null)
                {
                    stringLinker.StringEqp.TryGetValue(gear.ItemID, out sr);
                }
            }
            catch (Exception ex)
            {
                labelItemStatus.Text = "ツールチップの生成に失敗しました：" + ex.Message;
            }

            if (gear == null)
            {
                return;
            }

            this.resetUnityTooltip();
            tooltipQuickView.NodeID = gear.ItemID;
            this.showUnityTooltip(
                gear,
                "eqp_" + gear.ItemID + "_" + RemoveInvalidFileNameChars(sr?.Name ?? "item") + ".png");
        }

        /// <summary>Unity モブ（<c>Mob/&lt;7 桁 id&gt;</c>）のクイックプレビュー。</summary>
        private void quickViewUnityMob(Wz_Node imageNode)
        {
            if (!this.stringLinker.HasValues)
            {
                this.LoadStringLinker();
            }

            Mob mob = null;
            StringResult sr = null;
            StringResult mbSr = null;
            StringResult waSr = null;
            try
            {
                mob = Mob.CreateFromNode(imageNode, PluginManager.FindWz);
                if (mob != null)
                {
                    if (stringLinker == null || !stringLinker.StringMob.TryGetValue(mob.ID, out sr))
                    {
                        sr = new StringResult();
                        sr.Name = "未知のモンスター";
                    }

                    if (stringLinker != null && CharaSimConfig.Default.Mob.EnableMonsterBook)
                    {
                        stringLinker.StringMonsterBook.TryGetValue(mob.ID, out mbSr);
                    }

                    if (stringLinker != null && CharaSimConfig.Default.Misc.EnableWorldArchive)
                    {
                        stringLinker.StringWorldArchiveMob.TryGetValue(mob.ID, out waSr);
                    }
                }
            }
            catch (Exception ex)
            {
                labelItemStatus.Text = "ツールチップの生成に失敗しました：" + ex.Message;
            }

            if (mob == null)
            {
                return;
            }

            this.resetUnityTooltip();
            tooltipQuickView.NodeID = mob.ID;
            this.applyUnityStringToTooltip(sr, mbSr, waSr);
            this.showUnityTooltip(
                mob, "mob_" + mob.ID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png");
        }

        /// <summary>Unity NPC（<c>Npc/&lt;7 桁 id&gt;</c>）のクイックプレビュー。</summary>
        private void quickViewUnityNpc(Wz_Node imageNode)
        {
            if (!this.stringLinker.HasValues)
            {
                this.LoadStringLinker();
            }

            Npc npc = null;
            StringResult sr = null;
            StringResult waSr = null;
            try
            {
                npc = Npc.CreateFromNode(
                    imageNode, PluginManager.FindWz,
                    getSpineDefaultFunc: this.pictureBoxEx1.GetSpineDefault);
                if (npc != null)
                {
                    if (stringLinker == null || !stringLinker.StringNpc.TryGetValue(npc.ID, out sr))
                    {
                        sr = new StringResult();
                        sr.Name = "未知のNPC";
                    }

                    if (stringLinker != null && CharaSimConfig.Default.Misc.EnableWorldArchive)
                    {
                        stringLinker.StringWorldArchiveNpc.TryGetValue(npc.ID, out waSr);
                    }
                }
            }
            catch (Exception ex)
            {
                labelItemStatus.Text = "ツールチップの生成に失敗しました：" + ex.Message;
            }

            if (npc == null)
            {
                return;
            }

            this.resetUnityTooltip();
            tooltipQuickView.NodeID = npc.ID;
            this.applyUnityStringToTooltip(sr, null, waSr);
            this.showUnityTooltip(
                npc, "npc_" + npc.ID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png");
        }

        /// <summary>
        /// Unity データセットのノードに対応する <see cref="Wz_Type"/>（ディレクトリ → 型）。Unity 以外のノードでは null。
        /// </summary>
        private Wz_Type? ResolveUnityWzType(Wz_Node node)
        {
            if (node == null)
            {
                return null;
            }

            // img 展開ツリー内のノード: 所属 img の索引キー（Character/Cap/01002000）で判定します。
            for (Wz_Node cursor = node; cursor != null; cursor = cursor.ParentNode)
            {
                if (cursor.Value is UnityAssetImage image)
                {
                    return ClassicWzTypeMap.TryGetWzType(image.Name);
                }
                if (cursor.Value is UnityJsonAsset json)
                {
                    return ClassicWzTypeMap.TryGetWzType(json.ImageKey);
                }
            }

            // ディレクトリ索引ツリー: データセットのルート直下のディレクトリ名で判定します。
            if (this.openedUnitySources == null || this.openedUnitySources.Count == 0)
            {
                return null;
            }
            Wz_Node root = node;
            while (root.ParentNode != null)
            {
                root = root.ParentNode;
            }
            foreach (UnityAssetDocument document in this.openedUnitySources.Values)
            {
                if (!ReferenceEquals(document.RootNode, root))
                {
                    continue;
                }
                Wz_Node category = node;
                while (category.ParentNode != null && !ReferenceEquals(category.ParentNode, root))
                {
                    category = category.ParentNode;
                }
                return ClassicWzTypeMap.TryGetWzType(category.Text);
            }
            return null;
        }

        /// <summary>
        /// Unity アセット img ノードの内容ルートノード（WZ の <see cref="Wz_Image"/> に相当）。
        /// </summary>
        private Wz_Node ResolveUnityImageNode(Wz_Node node)
        {
            if (!(node?.Value is UnityAssetImage image))
            {
                return null;
            }
            try
            {
                return image.GetRootedNode();
            }
            catch (Exception ex) when (ex is UnityException || ex is ClassicAssetException || ex is WzjsException)
            {
                return null;
            }
        }

        /// <summary>
        /// 開いている Unity データセット内を WZ 形式のパスで検索します（WZ で見つからない場合の代替）。
        /// </summary>
        private Wz_Node FindUnityNodeByPath(string wzPath)
        {
            if (this.openedUnitySources == null || this.openedUnitySources.Count == 0
                || string.IsNullOrEmpty(wzPath))
            {
                return null;
            }

            // Unity クライアント比較中は、比較対象のデータセットだけを参照します（新旧の内容を混ぜない）。
            ClassicWzSource preferredSource = Comparer.EasyComparer.PreferredUnitySource;
            if (preferredSource != null)
            {
                UnityAssetDocument preferredDoc = this.openedUnitySources.Values
                    .FirstOrDefault(doc => doc.Source == preferredSource);
                return preferredDoc == null ? null : FindUnityNodeInDocument(preferredDoc, wzPath);
            }

            foreach (UnityAssetDocument document in this.openedUnitySources.Values)
            {
                Wz_Node node = FindUnityNodeInDocument(document, wzPath);
                if (node != null)
                {
                    return node;
                }
            }
            return null;
        }

        private static Wz_Node FindUnityNodeInDocument(UnityAssetDocument document, string wzPath)
        {
            try
            {
                Wz_Node node = document.Source.FindNode(wzPath);
                if (node != null)
                {
                    return RootUnityNode(node);
                }
                node = FindUnityNodeBySegments(document.RootNode, wzPath);
                if (node != null)
                {
                    return RootUnityNode(node);
                }
            }
            catch (Exception ex) when (ex is UnityException || ex is ClassicAssetException || ex is WzjsException)
            {
                // 単一アセットのデコード失敗は他の検索に影響しません。
            }
            return null;
        }

        /// <summary>img 内容ノードに上位ノードチェーンを補い、WZ 形式のパス判定を可能にします。</summary>
        private static Wz_Node RootUnityNode(Wz_Node node)
        {
            if (node == null)
            {
                return null;
            }
            UnityAssetImage image = node.Value as UnityAssetImage
                ?? node.GetNodeWzImage() as UnityAssetImage;
            if (image != null)
            {
                image.GetRootedNode();
            }
            return node;
        }

        /// <summary>
        /// Unity ディレクトリ索引ツリーを 1 セグメントずつ辿ります（名前は <c>.img</c> の欠落を許容）。
        /// img ノードに遭遇したら内容を展開してから続行します。
        /// </summary>
        private static Wz_Node FindUnityNodeBySegments(Wz_Node root, string wzPath)
        {
            if (root == null)
            {
                return null;
            }
            Wz_Node node = root;
            foreach (string rawSegment in wzPath.Split('/', '\\'))
            {
                if (rawSegment.Length == 0)
                {
                    continue;
                }
                string segment = rawSegment.EndsWith(".img", StringComparison.OrdinalIgnoreCase)
                    ? rawSegment.Substring(0, rawSegment.Length - 4)
                    : rawSegment;
                node = FindUnityChildByName(node, segment);
                if (node == null)
                {
                    return null;
                }
                if (node.Value is UnityAssetImage image)
                {
                    node = image.GetRootedNode();
                }
            }
            return node;
        }

        private static Wz_Node FindUnityChildByName(Wz_Node parent, string name)
        {
            foreach (Wz_Node child in parent.Nodes)
            {
                if (string.Equals(child.Text, name, StringComparison.OrdinalIgnoreCase))
                {
                    return child;
                }
            }
            return null;
        }

        /// <summary>Unity キャラクターアクション img の索引キー（各アクションのフレーム遅延の取得元）。</summary>
        private const string UnityCharacterImageKey = "Character/00002000";

        /// <summary>
        /// Unity アセットのアクション遅延: <c>Character/00002000/&lt;action&gt;/&lt;frame&gt;/delay</c>
        /// 絶対値を加算します。対応するデータがない場合は null を返します（tooltip には 0 が表示されます）。
        /// </summary>
        private int? ResolveUnityActionDelay(string actionName)
        {
            if (this.openedUnitySources == null || string.IsNullOrEmpty(actionName))
            {
                return null;
            }

            foreach (UnityAssetDocument document in this.openedUnitySources.Values)
            {
                int? delay;
                try
                {
                    delay = document.Source.GetActionDelay(UnityCharacterImageKey, actionName);
                }
                catch (Exception ex) when (ex is UnityException || ex is ClassicAssetException)
                {
                    continue;
                }
                if (delay.HasValue)
                {
                    return delay;
                }
            }
            return null;
        }

        /// <summary>
        /// Unity マップ（<c>Map/Map/Map&lt;N&gt;/&lt;9 桁 id&gt;</c>）のクイックプレビュー（miniMap のサムネイルを含む）。
        /// </summary>
        private void quickViewUnityMap(Wz_Node imageNode, UnityWzImage unityImage)
        {
            if (!this.stringLinker.HasValues)
            {
                this.LoadStringLinker();
            }

            Map map = null;
            StringResult sr = null;
            try
            {
                // Map.CreateFromNode は WZ 形式のパスで link / NPC / モブなどの関連ノードを検索するため、
                // まず Unity データセットを検索し、見つからない場合のみ WZ にフォールバックします。
                GlobalFindNodeFunction finder = path =>
                    unityImage.FindNode(path) ?? PluginManager.FindWz(path);
                map = Map.CreateFromNode(imageNode, finder);
                if (map != null && (stringLinker == null
                    || !stringLinker.StringMap.TryGetValue(map.MapID, out sr)))
                {
                    sr = new StringResult();
                    sr.Name = "未知のマップ";
                }
            }
            catch (Exception ex)
            {
                labelItemStatus.Text = "ツールチップの生成に失敗しました：" + ex.Message;
            }

            if (map == null)
            {
                return;
            }

            this.resetUnityTooltip();
            tooltipQuickView.NodeID = map.MapID;
            this.applyUnityStringToTooltip(sr, null, null);
            this.showUnityTooltip(
                map, "map_" + map.MapID + "_"
                    + RemoveInvalidFileNameChars((sr.Name ?? "unknown").Replace(" : ", ":")) + ".png");
        }

        /// <summary>
        /// Unity クエスト（<c>Quest/QuestInfo/&lt;id&gt;</c>）のクイックプレビュー。
        /// <para>
        /// Classic ではクエストデータが <c>Quest/QuestInfo</c>、<c>Quest/Check</c>、
        /// <c>Quest/Act</c>、<c>Quest/Say</c> の 4 つの img に分割され、テキストは
        /// <c>String/&lt;locale&gt;/QuestData</c>。ここで従来の WZ の形に組み直します。
        /// <c>Quest/QuestInfo.img/&lt;id&gt;</c> の形に整えたうえで <see cref="Quest.CreateFromNode"/> に渡します。
        /// </para>
        /// </summary>
        private void quickViewUnityQuest(Wz_Node selectedNode, UnityWzImage unityImage)
        {
            Wz_Node questIdNode;
            if (selectedNode.Value is UnityWzImage)
            {
                questIdNode = selectedNode;
            }
            else
            {
                try
                {
                    questIdNode = GetUnityImageChildNode(selectedNode, unityImage.GetRootedNode());
                }
                catch (Exception ex)
                {
                    labelItemStatus.Text = "ツールチップの生成に失敗しました：" + ex.Message;
                    return;
                }
            }

            int questId;
            if (questIdNode == null || !int.TryParse(questIdNode.Text, out questId))
            {
                // QuestInfo img 自体を選択した場合は表示できるクエストがありません。
                return;
            }

            if (!this.stringLinker.HasValues)
            {
                this.LoadStringLinker();
            }

            Quest quest = null;
            try
            {
                Wz_Node questImg = this.BuildUnityQuestImage(questIdNode, questId, unityImage);
                GlobalFindNodeFunction finder = path =>
                    unityImage.FindNode(path) ?? PluginManager.FindWz(path);
                GlobalFindNodeFunction2 finder2 = (path, wzf) => finder(path);
                quest = Quest.CreateFromNode(questImg, finder, finder2);
            }
            catch (Exception ex)
            {
                labelItemStatus.Text = "ツールチップの生成に失敗しました：" + ex.Message;
            }

            if (quest == null)
            {
                return;
            }

            this.resetUnityTooltip();
            tooltipQuickView.NodeName = quest.Name;
            tooltipQuickView.Desc = string.Join("\r\n", quest.Desc);
            tooltipQuickView.QuestLvmin = quest.Lvmin;
            if (quest.Desc.Count() == 3)
            {
                tooltipQuickView.QuestAvailable = quest.Desc[0];
                tooltipQuickView.QuestProgress = quest.Desc[1];
                tooltipQuickView.QuestComplete = quest.Desc[2];
            }
            else
            {
                tooltipQuickView.QuestAvailable = "";
                tooltipQuickView.QuestProgress = "";
                tooltipQuickView.QuestComplete = "";
            }
            tooltipQuickView.QuestCategory = quest.Category.Count() == 2
                ? "" + quest.Category[0] + "-" + quest.Category[1]
                : "0-0";
            tooltipQuickView.Pdesc = quest.DemandBase;
            tooltipQuickView.Hdesc = quest.DemandSummary;
            tooltipQuickView.AutoDesc = quest.PlaceSummary;
            tooltipQuickView.DescLeftAlign = quest.Summary;
            tooltipQuickView.NodeID = quest.ID;
            quest.State = tooltipQuickView.QuestRender.DefaultState;
            this.showUnityTooltip(
                quest, "quest_" + quest.ID + "_" + RemoveInvalidFileNameChars(quest.Name) + ".png");
        }

        /// <summary>
        /// Classic で分割されたクエストアセットを WZ 形式の img ノードに組み立てます:
        /// <c>&lt;id&gt;/QuestInfo</c>（QuestInfo img）と <c>&lt;id&gt;/Check</c>（Check img）。
        /// </summary>
        private Wz_Node BuildUnityQuestImage(Wz_Node questInfoNode, int questId, UnityWzImage unityImage)
        {
            Wz_Node img = new Wz_Node(questId.ToString());

            // QuestInfo/メッセージ: まずデータセット内のフィールドを設定し、文字列テーブルで上書きします（表示テキストは文字列テーブルが正）。
            Wz_Node info = img.Nodes.Add("QuestInfo");
            CopyWzNodeChildren(questInfoNode, info);

            // データセット内の name はプレースホルダーノード（値が空）の場合があるため、先に除去して文字通りの "name" が表示されないようにします。
            RemoveChildByName(info, "name");

            Wz_Node check = unityImage.FindNode("Quest/Check/" + questId);
            if (check != null)
            {
                Wz_Node checkImg = img.Nodes.Add("Check");
                CopyWzNodeChildren(check, checkImg);
            }

            string name = this.ApplyQuestStrings(info, questId, unityImage);
            SetOrAddChildValue(info, "name", string.IsNullOrEmpty(name) ? "未知のクエスト" : name);
            return img;
        }

        /// <summary>
        /// <c>String/&lt;locale&gt;/QuestData/&lt;id&gt;</c> でクエストの表示テキストを補います
        /// （name → name、Info/&lt;n&gt; → 0/1/2、demandSummary/rewardSummary）。クエスト名を返します。
        /// </summary>
        private string ApplyQuestStrings(Wz_Node info, int questId, UnityWzImage unityImage)
        {
            UnityAssetDocument document = this.openedUnitySources == null ? null
                : this.openedUnitySources.Values.FirstOrDefault(
                    doc => ReferenceEquals(doc.Source, unityImage.Source));
            Wz_Node questNode = document?.StringTables?.QuestNode;
            if (questNode == null)
            {
                return null;
            }

            string id = questId.ToString();
            Wz_Node questInfo = null;
            Wz_Node dataNode = FindChildByName(questNode, "QuestData");
            foreach (Wz_Node node in dataNode?.Nodes ?? Enumerable.Empty<Wz_Node>())
            {
                if (string.Equals(node.Text.Replace(".img", ""), id, StringComparison.Ordinal))
                {
                    questInfo = FindChildByName(node, "QuestInfo") ?? node;
                    break;
                }
            }
            if (questInfo == null)
            {
                return null;
            }

            // String/<region>/QuestData/<id>/name
            string name = FindChildByName(questInfo, "name")?.GetValueEx<string>(null);

            Wz_Node stringInfo = FindChildByName(questInfo, "Info");
            foreach (Wz_Node node in stringInfo?.Nodes ?? Enumerable.Empty<Wz_Node>())
            {
                if (node.Value == null)
                {
                    continue;
                }
                string value = node.GetValueEx<string>(null);
                int stage;
                if (int.TryParse(node.Text, out stage))
                {
                    // 段階説明 → WZ の QuestInfo/0、1、2…
                    SetOrAddChildValue(info, stage.ToString(), value);
                    continue;
                }
                switch (node.Text.ToLowerInvariant())
                {
                    case "demandsummary":
                        SetOrAddChildValue(info, "demandSummary", value);
                        break;
                    case "rewardsummary":
                        SetOrAddChildValue(info, "rewardSummary", value);
                        break;
                }
            }
            return name;
        }

        /// <summary>名前で子ノードを検索します（まず完全一致、次に大文字小文字を無視）。</summary>
        private static Wz_Node FindChildByName(Wz_Node parent, string name)
        {
            if (parent == null || name == null)
            {
                return null;
            }
            Wz_Node child = parent.Nodes[name];
            if (child != null)
            {
                return child;
            }
            foreach (Wz_Node candidate in parent.Nodes)
            {
                if (string.Equals(candidate.Text, name, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }
            return null;
        }

        /// <summary>指定名の子ノードを削除します（大文字小文字を無視）。</summary>
        private static void RemoveChildByName(Wz_Node parent, string name)
        {
            List<Wz_Node> keep = new List<Wz_Node>();
            bool removed = false;
            foreach (Wz_Node child in parent.Nodes)
            {
                if (string.Equals(child.Text, name, StringComparison.OrdinalIgnoreCase))
                {
                    removed = true;
                }
                else
                {
                    keep.Add(child);
                }
            }
            if (!removed)
            {
                return;
            }
            parent.Nodes.Clear();
            foreach (Wz_Node child in keep)
            {
                parent.Nodes.Add(child);
            }
        }

        /// <summary>コピー元ノードのサブツリーをコピー先ノード配下に複製します（親子関係は共有しません）。</summary>
        private static void CopyWzNodeChildren(Wz_Node source, Wz_Node target)
        {
            foreach (Wz_Node child in source.Nodes)
            {
                target.Nodes.Add(CloneWzNode(child));
            }
        }

        private static Wz_Node CloneWzNode(Wz_Node source)
        {
            Wz_Node clone = new Wz_Node(source.Text);
            clone.Value = source.Value;
            CopyWzNodeChildren(source, clone);
            return clone;
        }

        /// <summary>子ノードの文字列値を設定します。ノードがなければ追加し、値が null なら変更しません。</summary>
        private static void SetOrAddChildValue(Wz_Node parent, string name, string value)
        {
            if (value == null)
            {
                return;
            }
            Wz_Node child = parent.Nodes[name];
            if (child == null)
            {
                child = parent.Nodes.Add(name);
            }
            child.Value = value;
        }

        /// <summary>ノードが Unity のスキルノード（img 内の <c>skill/&lt;id&gt;</c>）か判定します。</summary>
        private static bool IsUnitySkillNode(Wz_Node node)
        {
           return node != null
               && node.ParentNode != null
               && string.Equals(node.ParentNode.Text, "skill", StringComparison.OrdinalIgnoreCase)
               && node.ParentNode.GetNodeWzImage() is UnityWzImage;
        }

        /// <summary>選択ノードから最寄りの <c>skill/&lt;id&gt;</c> ノードを探します。</summary>
        private static Wz_Node FindUnitySkillNode(Wz_Node node)
        {
           for (Wz_Node cursor = node; cursor != null; cursor = cursor.ParentNode)
           {
               if (IsUnitySkillNode(cursor))
               {
                   return cursor;
               }
           }
           return null;
        }

        /// <summary>
        /// Unity スキル（<c>Skill/&lt;職業&gt;</c> img 内の <c>skill/&lt;id&gt;</c> ノード）のクイックプレビュー。
        /// </summary>
        private void quickViewUnitySkill(Wz_Node selectedNode)
        {
            // WZ の Skill.wz\<職業>.img\skill\<id> に対応します。img 内の子ノードを選んだ場合も
            // 最寄りの skill/<id> ノードで tooltip を表示します。
            Wz_Node skillNode = FindUnitySkillNode(selectedNode);
            if (skillNode == null)
            {
                return;
            }

            if (!this.stringLinker.HasValues)
            {
                this.LoadStringLinker();
            }

            Skill skill = null;
            StringResult sr = null;
            try
            {
                skill = Skill.CreateFromNode(skillNode, PluginManager.FindWz, PluginManager.FindWz);
                if (skill != null)
                {
                    switch (this.skillDefaultLevel)
                    {
                        case DefaultLevel.Level0: skill.Level = 0; break;
                        case DefaultLevel.Level1: skill.Level = 1; break;
                        case DefaultLevel.LevelMax: skill.Level = skill.MaxLevel; break;
                        case DefaultLevel.LevelMaxWithCO: skill.Level = skill.MaxLevel + 2; break;
                    }

                    if (stringLinker == null || !stringLinker.StringSkill.TryGetValue(skill.SkillID, out sr))
                    {
                        sr = new StringResultSkill();
                        sr.Name = "未知のスキル";
                    }
                }
            }
            catch (Exception ex)
            {
                labelItemStatus.Text = "ツールチップの生成に失敗しました：" + ex.Message;
            }

            if (skill == null)
            {
                return;
            }

            this.resetUnityTooltip();
            tooltipQuickView.NodeID = skill.SkillID;
            this.applyUnityStringToTooltip(sr, null, null);
            this.showUnityTooltip(
                skill, "skill_" + skill.SkillID + "_" + RemoveInvalidFileNameChars(sr.Name) + ".png");
        }

        private void comboBoxItemLanguage_SelectedIndexChanged(object sender, EventArgs e)
        {
            DevComponents.Editors.ComboItem item = comboBoxItemLanguage.SelectedItem as DevComponents.Editors.ComboItem;

            if (item != null)
            {
                GearGraphics.SetFontFamily(item.Text);
                ConfigManager.Reload();
                CharaSimConfig.Default.SelectedFontIndex = comboBoxItemLanguage.SelectedIndex;
                ConfigManager.Save();
            }
        }

        private void buttonItemClearSetItems_Click(object sender, EventArgs e)
        {
            int count = CharaSimLoader.LoadedSetItems.Count;
            CharaSimLoader.LoadedSetItems.Clear();
            CharaSimLoader.LoadedAstraSubWeapons.Clear();
            labelItemStatus.Text = count + "セットアイテムが統合されました。";
        }

        private void buttonItemClearExclusiveEquips_Click(object sender, EventArgs e)
        {
            int count = CharaSimLoader.LoadedExclusiveEquips.Count;
            CharaSimLoader.LoadedExclusiveEquips.Clear();
            labelItemStatus.Text = count + "重複しないアイテムが統合されました。";
        }

        private void buttonItemClearCommodities_Click(object sender, EventArgs e)
        {
            int count = CharaSimLoader.LoadedCommoditiesBySN.Count;
            CharaSimLoader.LoadedCommoditiesBySN.Clear();
            CharaSimLoader.LoadedCommoditiesByItemId.Clear();
            foreach (var dict in CharaSimLoader.LoadedCommodityPricesByItemId)
            {
                dict.Clear();
            }
            labelItemStatus.Text = count + "個のポイントアイテムが統合されました。";
        }

        private void buttonItemCharItem_CheckedChanged(object sender, EventArgs e)
        {
            if (buttonItemCharItem.Checked)
                this.charaSimCtrl.UIItem.Refresh();
            this.charaSimCtrl.UIItem.Visible = buttonItemCharItem.Checked;
        }

        private void btnWorldArchiveBrowser_Click(object sender, EventArgs e)
        {
            if (PluginManager.FindWz(Wz_Type.Base) == null)
            {
                ToastNotification.Show(this, $"エラー: Base.wz ファイルを開けませんでした。", null, 2000, eToastGlowColor.Red, eToastPosition.TopCenter);
                return;
            }
            if (openedWz.Count > 1)
            {
                ToastNotification.Show(this, $"エラー: この機能を使用する前に、Base.wz を1つだけ開いてください。", null, 4000, eToastGlowColor.Red, eToastPosition.TopCenter);
                return;
            }
            Wz_Node etcWaNode = PluginManager.FindWz(Wz_Type.Etc)?.FindNodeByPath("worldArchive.img");
            Wz_Node uiWaNode = PluginManager.FindWz(Wz_Type.UI)?.FindNodeByPath("UIworldArchive.img");
            Wz_Node uiWaBonusNode = PluginManager.FindWz(Wz_Type.UI)?.FindNodeByPath("UIWorldArchiveBonusBook.img");
            if (etcWaNode == null || uiWaNode == null || uiWaBonusNode == null)
            {
                ToastNotification.Show(this, $"エラー: ワールドアーカイブはこのクライアントには実装されていません。", null, 2000, eToastGlowColor.Red, eToastPosition.TopCenter);
                return;
            }
            foreach (Form form in Application.OpenForms)
            {
                if (form is FrmWorldArchiveBrowser && !form.IsDisposed)
                {
                    form.Show();
                    form.BringToFront();
                    return;
                }
            }
            FrmWorldArchiveBrowser frmWorldArchiveBrowser = new FrmWorldArchiveBrowser(styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark);
            frmWorldArchiveBrowser.EtcWaNode = etcWaNode;
            frmWorldArchiveBrowser.UiWaNode = uiWaNode;
            frmWorldArchiveBrowser.UiWaBonusNode = uiWaBonusNode;
            frmWorldArchiveBrowser.MobNode = PluginManager.FindWz(Wz_Type.Mob);
            frmWorldArchiveBrowser.NpcNode = PluginManager.FindWz(Wz_Type.Npc);
            frmWorldArchiveBrowser.stringLinker = this.stringLinker;
            frmWorldArchiveBrowser.regionID = 0;
            frmWorldArchiveBrowser.typeID = 0;
            frmWorldArchiveBrowser._mainForm = this;
            frmWorldArchiveBrowser.LoadCmbRegion();
            frmWorldArchiveBrowser.Show();
        }

        private void btnMonsterBookBrowser_Click(object sender, EventArgs e)
        {
            int clientCount = this.openedWz.Count
                + (this.openedUnitySources == null ? 0 : this.openedUnitySources.Count);
            if (clientCount == 0)
            {
                ToastNotification.Show(this, "エラー: クライアントのデータが開かれていません。", null, 2000, eToastGlowColor.Red, eToastPosition.TopCenter);
                return;
            }
            if (clientCount > 1)
            {
                ToastNotification.Show(this, "エラー: この機能を使用する前に、クライアントを1つだけ開いてください。", null, 4000, eToastGlowColor.Red, eToastPosition.TopCenter);
                return;
            }

            Wz_Node monsterBookNode = this.FindMonsterBookNode();
            if (monsterBookNode == null)
            {
                ToastNotification.Show(this, "エラー: モンスターブックはこのクライアントには実装されていません。", null, 3000, eToastGlowColor.Red, eToastPosition.TopCenter);
                return;
            }
            Wz_Node monsterBookStringNode = this.FindMonsterBookStringNode();
            if (!this.stringLinker.HasValues)
            {
                this.LoadStringLinker();
            }
            foreach (Form form in Application.OpenForms)
            {
                if (form is FrmMonsterBookBrowser && !form.IsDisposed)
                {
                    FrmMonsterBookBrowser openedForm = (FrmMonsterBookBrowser)form;
                    openedForm.stringLinker = this.stringLinker;
                    openedForm.MonsterBookNode = monsterBookNode;
                    openedForm.MonsterBookStringNode = monsterBookStringNode;
                    openedForm._mainForm = this;
                    form.Show();
                    form.BringToFront();
                    openedForm.BeginLoadMobList();
                    return;
                }
            }
            FrmMonsterBookBrowser frmMonsterBookBrowser = new FrmMonsterBookBrowser();
            frmMonsterBookBrowser.stringLinker = this.stringLinker;
            frmMonsterBookBrowser.MonsterBookNode = monsterBookNode;
            frmMonsterBookBrowser.MonsterBookStringNode = monsterBookStringNode;
            frmMonsterBookBrowser._mainForm = this;
            frmMonsterBookBrowser.Show();
            frmMonsterBookBrowser.BeginLoadMobList();
        }

        /// <summary>
        /// MonsterBook の内容ノードを探します。モンスター ID はこのノードの子として並びます。
        /// Unity クライアントデータ（<c>/MonsterBook</c>）を優先し、WZ の
        /// <c>String.wz/MonsterBook.img</c>、または単体で開いた <c>MonsterBook.img</c> にも対応します。
        /// </summary>
        private Wz_Node FindMonsterBookNode()
        {
            foreach (UnityAssetDocument document in this.openedUnitySources.Values)
            {
                UnityWzImage unityImage = document.Source.GetWzImage("MonsterBook");
                if (unityImage != null && unityImage.TryExtract())
                {
                    return unityImage.Node;
                }
            }

            // WZ では展開済みの内容ノードが返るため、img ノードかどうかを確認します。
            Wz_Node wzBookNode = PluginManager.FindWz(@"String\MonsterBook.img");
            if (wzBookNode != null && !(wzBookNode.Value is Wz_Image))
            {
                return wzBookNode;
            }

            foreach (Wz_Structure wzs in this.openedWz)
            {
                Wz_Image image = FindMonsterBookImage(wzs.WzNode, 3);
                if (image != null && image.TryExtract())
                {
                    return image.Node;
                }
            }

            return null;
        }

        /// <summary>
        /// Unity データセットの文字列テーブル（<c>String/&lt;region&gt;/MonsterBook</c>）を返します。
        /// 子ノード名がモンスター ID で、ノード値が説明文です（MonsterBook アセット側の
        /// <c>episode</c> は話数の番号のみのため、説明文はこちらから取得します）。
        /// </summary>
        private Wz_Node FindMonsterBookStringNode()
        {
            if (this.openedUnitySources == null)
            {
                return null;
            }

            foreach (UnityAssetDocument document in this.openedUnitySources.Values)
            {
                Wz_Node node = document.StringTables?.StringNode?.FindNodeByPath("MonsterBook.img");
                if (node != null && node.Nodes.Count > 0)
                {
                    return node;
                }
            }
            return null;
        }

        /// <summary>開いている WZ から <c>MonsterBook.img</c> のイメージノードを探します。</summary>
        private static Wz_Image FindMonsterBookImage(Wz_Node node, int depth)
        {
            if (node == null || depth < 0)
            {
                return null;
            }

            if (string.Equals(node.Text, "MonsterBook.img", StringComparison.OrdinalIgnoreCase)
                && node.Value is Wz_Image image)
            {
                return image;
            }

            foreach (Wz_Node child in node.Nodes)
            {
                Wz_Image found = FindMonsterBookImage(child, depth - 1);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        public void RedirectToNode(Wz_Node node)
        {
            if (OnSelectedWzNode(node))
            {
                tooltipQuickView.BringToFront();
            }
        }

        private void buttonItemAddItem_Click(object sender, EventArgs e)
        {
            bool success;

            success = this.charaSimCtrl.UIItem.AddItem(this.tooltipQuickView.TargetItem as ItemBase);
            if (!success)
            {
                labelItemStatus.Text = "選択したアイテムは存在しないか、使用できなくなりました。";
            }
        }

        private void afrm_KeyDown(object sender, KeyEventArgs e)
        {
            AfrmTooltip frm = sender as AfrmTooltip;
            if (frm == null)
                return;

            bool doMove = true;
            Skill skill = frm.TargetItem as Skill;
            if (skill != null)
            {
                switch (e.KeyCode)
                {
                    case Keys.Oemplus:
                    case Keys.Add:
                        skill.Level += 1;
                        frm.Refresh();
                        return;

                    case Keys.OemMinus:
                    case Keys.Subtract:
                        skill.Level -= 1;
                        frm.Refresh();
                        return;

                    case Keys.OemOpenBrackets:
                        skill.Level -= this.skillInterval;
                        frm.Refresh();
                        return;
                    case Keys.OemCloseBrackets:
                        skill.Level += this.skillInterval;
                        frm.Refresh();
                        return;

                    case Keys.PageDown:
                        skill.PerJobIndex += 1;
                        frm.Refresh();
                        return;

                    case Keys.PageUp:
                        skill.PerJobIndex -= 1;
                        frm.Refresh();
                        return;
                }
            }

            Quest quest = frm.TargetItem as Quest;
            if (quest != null && !frm.QuestRender.ShowAllStates)
            {
                switch (e.KeyCode)
                {
                    case Keys.Right:
                        if (!e.Control)
                        {
                            quest.State += 1;
                            doMove = false;
                            frm.Refresh();
                            return;
                        }
                        break;
                    case Keys.Oemplus:
                    case Keys.Add:
                        quest.State += 1;
                        frm.Refresh();
                        return;

                    case Keys.Left:
                        if (!e.Control)
                        {
                            quest.State -= 1;
                            doMove = false;
                            frm.Refresh();
                            return;
                        }
                        break;
                    case Keys.OemMinus:
                    case Keys.Subtract:
                        quest.State -= 1;
                        frm.Refresh();
                        return;
                }
            }


            Npc npc = frm.TargetItem as Npc;
            if (npc != null)
            {
                switch (e.KeyCode)
                {
                    case Keys.Oemplus:
                    case Keys.Add:
                        npc.IllustIndex += 1;
                        frm.Refresh();
                        return;

                    case Keys.OemMinus:
                    case Keys.Subtract:
                        npc.IllustIndex -= 1;
                        frm.Refresh();
                        return;
                }
            }

            Mob mob = frm.TargetItem as Mob;
            if (mob != null)
            {
                switch (e.KeyCode)
                {
                    case Keys.Oemplus:
                    case Keys.Add:
                        mob.MobGroupIndex += 1;
                        frm.Refresh();
                        return;

                    case Keys.OemMinus:
                    case Keys.Subtract:
                        mob.MobGroupIndex -= 1;
                        frm.Refresh();
                        return;
                }
            }

            switch (e.KeyCode)
            {
                case Keys.Escape:
                    frm.Hide();
                    return;
                case Keys.Up:
                    if (doMove) frm.Top -= 1;
                    return;
                case Keys.Down:
                    if (doMove) frm.Top += 1;
                    return;
                case Keys.Left:
                    if (doMove) frm.Left -= 1;
                    return;
                case Keys.Right:
                    if (doMove) frm.Left += 1;
                    return;
            }
        }

        private void afrm_VisibleChanged(object sender, EventArgs e)
        {
            if (sender is AfrmItem)
            {
                buttonItemCharItem.Checked = ((AfrmItem)sender).Visible;
            }
            else if (sender is AfrmStat)
            {
                buttonItemCharaStat.Checked = ((AfrmStat)sender).Visible;
            }
        }

        private void buttonItemCharaStat_CheckedChanged(object sender, EventArgs e)
        {
            if (buttonItemCharaStat.Checked)
            {
                this.charaSimCtrl.UIStat.Refresh();
            }
            this.charaSimCtrl.UIStat.Visible = buttonItemCharaStat.Checked;
        }


        private void buttonItemQuickViewSetting_Click(object sender, EventArgs e)
        {
            using (FrmQuickViewSetting frm = new FrmQuickViewSetting())
            {
                frm.Load(CharaSimConfig.Default);

                if (frm.ShowDialog() == DialogResult.OK)
                {
                    ConfigManager.Reload();
                    frm.Save(CharaSimConfig.Default);
                    ConfigManager.Save();
                    UpdateCharaSimSettings();
                }
            }
        }
        #endregion

        #region 实现插件接口
        Office2007RibbonForm PluginContextProvider.MainForm
        {
            get { return this; }
        }

        DotNetBarManager PluginContextProvider.DotNetBarManager
        {
            get { return this.dotNetBarManager1; }
        }

        IList<Wz_Structure> PluginContextProvider.LoadedWz
        {
            get { return new System.Collections.ObjectModel.ReadOnlyCollection<Wz_Structure>(this.openedWz); }
        }

        Wz_Node PluginContextProvider.SelectedNode1
        {
            get { return advTree1.SelectedNode.AsWzNode(); }
        }

        Wz_Node PluginContextProvider.SelectedNode2
        {
            get { return advTree2.SelectedNode.AsWzNode(); }
        }

        Wz_Node PluginContextProvider.SelectedNode3
        {
            get { return advTree3.SelectedNode.AsWzNode(); }
        }

        bool PluginContextProvider.SelectNode(Wz_Node node)
        {
            if (node == null)
            {
                return false;
            }
            if (this.InvokeRequired)
            {
                return (bool)this.Invoke(new Func<Wz_Node, bool>(((PluginContextProvider)this).SelectNode), node);
            }
            return this.OnSelectedWzNode(node);
        }

        private EventHandler<WzNodeEventArgs> selectedNode1Changed;
        private EventHandler<WzNodeEventArgs> selectedNode2Changed;
        private EventHandler<WzNodeEventArgs> selectedNode3Changed;
        private EventHandler<WzStructureEventArgs> wzOpened;
        private EventHandler<WzStructureEventArgs> wzClosing;

        event EventHandler<WzNodeEventArgs> PluginContextProvider.SelectedNode1Changed
        {
            add { selectedNode1Changed += value; }
            remove { selectedNode1Changed -= value; }
        }

        event EventHandler<WzNodeEventArgs> PluginContextProvider.SelectedNode2Changed
        {
            add { selectedNode2Changed += value; }
            remove { selectedNode2Changed -= value; }
        }

        event EventHandler<WzNodeEventArgs> PluginContextProvider.SelectedNode3Changed
        {
            add { selectedNode3Changed += value; }
            remove { selectedNode3Changed -= value; }
        }

        event EventHandler<WzStructureEventArgs> PluginContextProvider.WzOpened
        {
            add { wzOpened += value; }
            remove { wzOpened -= value; }
        }

        event EventHandler<WzStructureEventArgs> PluginContextProvider.WzClosing
        {
            add { wzClosing += value; }
            remove { wzClosing -= value; }
        }

        StringLinker PluginContextProvider.DefaultStringLinker
        {
            get { return this.stringLinker; }
        }

        AlphaForm PluginContextProvider.DefaultTooltipWindow
        {
            get { return this.tooltipQuickView; }
        }

        eStyle PluginContextProvider.MainStyle
        {
            get { return this.styleManager1.ManagerStyle; }
        }

        private EventHandler mainStyleChanged;

        event EventHandler PluginContextProvider.MainStyleChanged
        {
            add { mainStyleChanged += value; }
            remove { mainStyleChanged -= value; }
        }

        private void RegisterPluginEvents()
        {
            advTree1.AfterNodeSelect += advTree1_AfterNodeSelect_Plugin;
            advTree2.AfterNodeSelect += advTree2_AfterNodeSelect_Plugin;
            advTree3.AfterNodeSelect += advTree3_AfterNodeSelect_Plugin;
        }

        private void advTree1_AfterNodeSelect_Plugin(object sender, AdvTreeNodeEventArgs e)
        {
            if (selectedNode1Changed != null)
            {
                var wzNode = ((PluginContextProvider)(this)).SelectedNode1;
                var args = new WzNodeEventArgs(wzNode);
                selectedNode1Changed(this, args);
            }
        }

        private void advTree2_AfterNodeSelect_Plugin(object sender, AdvTreeNodeEventArgs e)
        {
            if (selectedNode2Changed != null)
            {
                var wzNode = ((PluginContextProvider)(this)).SelectedNode2;
                var args = new WzNodeEventArgs(wzNode);
                selectedNode2Changed(this, args);
            }
        }

        private void advTree3_AfterNodeSelect_Plugin(object sender, AdvTreeNodeEventArgs e)
        {
            if (selectedNode3Changed != null)
            {
                var wzNode = ((PluginContextProvider)(this)).SelectedNode3;
                var args = new WzNodeEventArgs(wzNode);
                selectedNode3Changed(this, args);
            }
        }

        protected virtual void OnWzOpened(WzStructureEventArgs e)
        {
            if (wzOpened != null)
            {
                wzOpened(this, e);
            }
        }

        protected virtual void OnWzClosing(WzStructureEventArgs e)
        {
            if (wzClosing != null)
            {
                wzClosing(this, e);
            }
        }
        #endregion

        private void btnEasyCompare_Click(object sender, EventArgs e)
        {
            if (compareThread != null)
            {
                // compareThread.Suspend();
                if (DialogResult.Yes == MessageBoxEx.Show("比較が進行中です。 中絶しますか?", "注意", MessageBoxButtons.YesNoCancel))
                {
                    // compareThread.Resume();
                    compareThread.Interrupt();
                    compareThread = null;
                    GC.Collect();
                }
                else
                {
                    // compareThread.Resume();
                }
                return;
            }

            List<UnityAssetDocument> unityDocuments = this.openedUnitySources == null
                ? new List<UnityAssetDocument>()
                : this.openedUnitySources.Values.ToList();
            if (this.openedWz.Count > 0 && unityDocuments.Count > 0)
            {
                MessageBoxEx.Show("WZベースのクライアントとUnityクライアントの比較はできません。\r\n同じ種類のクライアントを2つ以上開いてください。", LocalizedString_JP.COMMON_ERROR);
                return;
            }

            bool compareUnity = unityDocuments.Count > 0;
            if (compareUnity ? unityDocuments.Count < 2 : this.openedWz.Count < 2)
            {
                MessageBoxEx.Show("比較を開始するには、2つ以上のWZファイルを開いてください。", LocalizedString_JP.COMMON_ERROR);
                return;
            }

            FolderBrowserDialog dlg = new FolderBrowserDialog();
            dlg.Description = "保存先のフォルダーを選択します。";

            if (dlg.ShowDialog() == DialogResult.OK)
            {
                Dictionary<string, bool> selectedNodes = new Dictionary<string, bool>();
                for (int i = 0; i < clbRootNode.Items.Count; i++)
                {
                    string item = clbRootNode.Items[i].ToString();
                    bool isChecked = clbRootNode.GetItemChecked(i);
                    selectedNodes[item] = isChecked;
                }
                clbRootNode.Visible = false;
                btnSelectDeselectAllNode.Visible = false;
                btnReverseNodeSelection.Visible = false;
                compareThread = new Thread(() =>
                {
                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                    EasyComparer comparer = new EasyComparer();
                    comparer.selectedNodes = selectedNodes;
                    comparer.Comparer.PngComparison = (WzPngComparison)cmbComparePng.SelectedItem;
                    comparer.Comparer.ResolvePngLink = chkResolvePngLink.Checked;
                    comparer.OutputPng = chkOutputPng.Checked;
                    comparer.OutputAddedImg = chkOutputAddedImg.Checked;
                    comparer.OutputRemovedImg = chkOutputRemovedImg.Checked;
                    comparer.OutputSkillTooltip = chkOutputSkillTooltip.Checked && selectedNodes["Skill"] && selectedNodes["String"];
                    comparer.OutputItemTooltip = chkOutputItemTooltip.Checked && selectedNodes["Item"] && selectedNodes["String"];
                    comparer.OutputGearTooltip = chkOutputEqpTooltip.Checked && selectedNodes["Character"] && selectedNodes["String"];
                    comparer.OutputMapTooltip = chkOutputMapTooltip.Checked && selectedNodes["Map"] && selectedNodes["String"];
                    comparer.OutputMobTooltip = chkOutputMobTooltip.Checked && selectedNodes["Mob"] && selectedNodes["String"];
                    comparer.OutputNpcTooltip = chkOutputNpcTooltip.Checked && selectedNodes["Npc"] && selectedNodes["String"];
                    comparer.OutputCashTooltip = chkOutputCashTooltip.Checked && selectedNodes["Item"] && selectedNodes["String"];
                    comparer.OutputQuestTooltip = chkOutputQuestTooltip.Checked && selectedNodes["Quest"];
                    comparer.OutputAchvTooltip = chkOutputAchvTooltip.Checked && selectedNodes["Etc"];
                    comparer.ShowObjectID = chkShowObjectID.Checked;
                    comparer.ShowChangeType = chkShowChangeType.Checked;
                    comparer.ShowPrice = chkShowPrice.Checked;
                    comparer.ShowMedalTag = CharaSimConfig.Default.Gear.ShowMedalTag;
                    comparer.ShowLinkedTamingMob = chkShowLinkedTamingMob.Checked;
                    comparer.SkipKMSContent = chkSkipKMSContent.Checked;
                    comparer.SkipGodChangseopDuplicatedNodes = chkSkipGodChangseopDuplicatedNodes.Checked;
                    comparer.PostChangesToDiscord = chkPostChangesToDiscord.Checked;
                    comparer.Enable22AniStyle = GearGraphics.is22aniStyle;
                    comparer.EnableLegacyUnityUI = CharaSimConfig.Default.Misc.EnableLegacyUnityUI;
                    comparer.EnableAssembleTooltip = CharaSimConfig.Default.Item.UseAssembleUI;
                    comparer.ShowDamageSkin = CharaSimConfig.Default.DamageSkin.ShowDamageSkin;
                    comparer.UseMiniSizeDamageSkin = CharaSimConfig.Default.DamageSkin.UseMiniSize;
                    comparer.AlwaysUseMseaFormatDamageSkin = CharaSimConfig.Default.DamageSkin.AlwaysUseMseaFormat;
                    comparer.DisplayDamageSkinUnitOnSingleLine = CharaSimConfig.Default.DamageSkin.DisplayUnitOnSingleLine;
                    comparer.UseInGameSpacing = CharaSimConfig.Default.DamageSkin.UseInGameSpacing;
                    comparer.DamageSkinNumber = CharaSimConfig.Default.DamageSkin.DamageSkinNumber;
                    comparer.AllowFamiliarOutOfBounds = CharaSimConfig.Default.Familiar.AllowOutOfBounds;
                    comparer.UseCTFamiliarUI = CharaSimConfig.Default.Familiar.UseCTFamiliarUI;
                    comparer.EnableWorldArchive = CharaSimConfig.Default.Misc.EnableWorldArchive;
                    comparer.ShowNpcQuotes = CharaSimConfig.Default.Npc.ShowNpcQuotes;
                    comparer.EnableMonsterBook = CharaSimConfig.Default.Mob.EnableMonsterBook;
                    comparer.LocatePetEquip = CharaSimConfig.Default.Misc.LocatePetEquip;
                    comparer.OutputChairAndRidingMount = chkOutputChairAndRidingMount.Checked;
                    comparer.AvatarCode = GetEasyCompareAvatarCode();
                    if (compareUnity)
                    {
                        // Unity クライアントには WZ の Base.wz が無いため、WZ 前提のオプションだけを無効化します。
                        // ツールチップ出力・椅子のアバター例は Unity データセットの構造から生成します。
                        comparer.SkipKMSContent = false;
                        comparer.SkipGodChangseopDuplicatedNodes = false;
                    }
                    comparer.StateInfoChanged += new EventHandler(comparer_StateInfoChanged);
                    comparer.StateDetailChanged += new EventHandler(comparer_StateDetailChanged);
                    comparer.ColorTable = new List<System.Drawing.Color>()
                    {
                        CustomCSSConfig.Default.BackgroundColor,
                        CustomCSSConfig.Default.NormalTextColor,
                        CustomCSSConfig.Default.ChangedBackgroundColor,
                        CustomCSSConfig.Default.AddedBackgroundColor,
                        CustomCSSConfig.Default.RemovedBackgroundColor,
                        CustomCSSConfig.Default.ChangedTextColor,
                        CustomCSSConfig.Default.AddedTextColor,
                        CustomCSSConfig.Default.RemovedTextColor,
                        CustomCSSConfig.Default.HyperlinkColor
                    };
                    try
                    {
                        if (compareUnity)
                        {
                            EasyCompareUnityClients(comparer, unityDocuments, dlg.SelectedPath);
                            return;
                        }

                        Wz_File fileNew = openedWz[0].wz_files[0];
                        Wz_File fileOld = openedWz[1].wz_files[0];

                        while (true)
                        {
                            string txt = string.Format("WZファイル:\r\n\r\n  新バージョン: {0} (V{1})\r\n  旧バージョン: {2} (V{3})\r\n\r\n「Yes」をクリックして比較を開始します。 旧バージョンと新しいバージョンを交換するには、「No」をクリックします。",
                                fileNew.Header.FileName,
                                fileNew.GetMergedVersion(),
                                fileOld.Header.FileName,
                                fileOld.GetMergedVersion()
                                );
                            switch (MessageBoxEx.Show(txt, "WZ比較", MessageBoxButtons.YesNoCancel))
                            {
                                case DialogResult.Yes:
                                    SetEasyCompareControlsEnabled(false);
                                    if (chkSkipKMSContent.Checked)
                                    {
                                        switch (MessageBoxEx.Show(this, "KMSコンテンツデータベースをダウンロードしますか?\r\n\r\n「No」を選択した場合は、KMSスキルのみをスキップします。", "WZ比較", MessageBoxButtons.YesNo))
                                        {
                                            case DialogResult.Yes:
                                                comparer.DownloadKMSContentDB = true;
                                                break;
                                            case DialogResult.No:
                                                comparer.DownloadKMSContentDB = false;
                                                break;
                                            default:
                                                return;
                                        }
                                    }
                                    comparer.EasyCompareWzFiles(fileNew, fileOld, dlg.SelectedPath);
                                    return;

                                case DialogResult.No:
                                    Wz_File tmp = fileNew;
                                    fileNew = fileOld;
                                    fileOld = tmp;
                                    break;

                                case DialogResult.Cancel:
                                default:
                                    return;
                            }
                        }

                    }
                    catch (ThreadAbortException)
                    {
                        MessageBoxEx.Show(this, "比較は一時停止されました。", LocalizedString_JP.COMMON_ERROR);
                    }
                    catch (Exception ex)
                    {
                        MessageBoxEx.Show(this, "比較は一時停止されました。" + ex.ToString(), LocalizedString_JP.COMMON_ERROR);
                    }
                    finally
                    {
                        sw.Stop();
                        compareThread = null;
                        labelXComp1.Text = "比較が完了しました。 時間が経過した：" + sw.Elapsed.ToString();
                        labelXComp2.Text = "";
                        SetEasyCompareControlsEnabled(true);
                        if (comparer.FailToExportNodes.Count > 0 || comparer.FailToExportTooltips.Count > 0)
                        {
                            string failData = Newtonsoft.Json.JsonConvert.SerializeObject(comparer.FailToExportNodes, Newtonsoft.Json.Formatting.Indented) + "\r\n" + Newtonsoft.Json.JsonConvert.SerializeObject(comparer.FailToExportTooltips, Newtonsoft.Json.Formatting.Indented);
                            File.WriteAllText(Path.Combine(dlg.SelectedPath, "fail_to_export_nodes.log"), failData, Encoding.UTF8);
                            MessageBoxEx.Show(this, "比較は完了しましたが、一部のノードは解析できません。\r\nエクスポートできないノードを確認するには、「OK」をクリックしてください。", "WZ比較", MessageBoxButtons.OK, MessageBoxIcon.Warning);
#if NET6_0_OR_GREATER
                            Process.Start(new ProcessStartInfo
                            {
                                UseShellExecute = true,
                                FileName = Path.Combine(dlg.SelectedPath, "fail_to_export_nodes.log"),
                            });
#else
            Process.Start(Path.Combine(dlg.SelectedPath, "fail_to_export_nodes.log"));
#endif
                        }
                    }
                });
                compareThread.Priority = ThreadPriority.Highest;
                compareThread.Start();
            }
        }

        /// <summary>比較中のオプション操作を一括で切り替える。</summary>
        private void SetEasyCompareControlsEnabled(bool enabled)
        {
            btnEasyCompare.Enabled = enabled;
            btnPreset.Enabled = enabled;
            clbRootNode.Enabled = enabled;
            btnSelectDeselectAllNode.Enabled = enabled;
            btnReverseNodeSelection.Enabled = enabled;
            btnCustomCSS.Enabled = enabled;
            cmbComparePng.Enabled = enabled;
            chkOutputPng.Enabled = enabled;
            chkResolvePngLink.Enabled = enabled;
            chkOutputAddedImg.Enabled = enabled;
            chkOutputRemovedImg.Enabled = enabled;
            chkOutputSkillTooltip.Enabled = enabled;
            chkOutputItemTooltip.Enabled = enabled;
            chkOutputEqpTooltip.Enabled = enabled;
            chkOutputMapTooltip.Enabled = enabled;
            chkOutputMobTooltip.Enabled = enabled;
            chkOutputNpcTooltip.Enabled = enabled;
            chkOutputQuestTooltip.Enabled = enabled;
            chkOutputAchvTooltip.Enabled = enabled;
            // chkOutputCashTooltip.Enabled = enabled;
            chkShowObjectID.Enabled = enabled;
            chkShowChangeType.Enabled = enabled;
            chkShowPrice.Enabled = enabled;
            chkShowLinkedTamingMob.Enabled = enabled;
            chkSkipKMSContent.Enabled = enabled;
            chkSkipGodChangseopDuplicatedNodes.Enabled = enabled;
            chkPostChangesToDiscord.Enabled = enabled;
            chkOutputChairAndRidingMount.Enabled = enabled;
            btnAvatarCode.Enabled = enabled && chkOutputChairAndRidingMount.Checked;
        }

        /// <summary>2 つの Unity クライアントを比較する（新旧の入れ替え確認を含む）。</summary>
        private void EasyCompareUnityClients(EasyComparer comparer, List<UnityAssetDocument> documents, string outputDir)
        {
            int indexNew = 0;
            int indexOld = 1;
            while (true)
            {
                UnityAssetDocument docNew = documents[indexNew];
                UnityAssetDocument docOld = documents[indexOld];
                string labelNew = GetUnityClientLabel(docNew);
                string labelOld = GetUnityClientLabel(docOld);

                string txt = string.Format("Unityクライアント:\r\n\r\n  新バージョン: {0}\r\n  旧バージョン: {1}\r\n\r\n「Yes」をクリックして比較を開始します。 旧バージョンと新しいバージョンを交換するには、「No」をクリックします。",
                    labelNew,
                    labelOld
                    );
                switch (MessageBoxEx.Show(txt, "Unity比較", MessageBoxButtons.YesNoCancel))
                {
                    case DialogResult.Yes:
                        SetEasyCompareControlsEnabled(false);
                        comparer.EasyCompareUnity(labelNew, docNew.Source, labelOld, docOld.Source, outputDir);
                        return;

                    case DialogResult.No:
                        int tmp = indexNew;
                        indexNew = indexOld;
                        indexOld = tmp;
                        break;

                    case DialogResult.Cancel:
                    default:
                        return;
                }
            }
        }

        private static string GetUnityClientLabel(UnityAssetDocument document)
        {
            string displayName = document == null || document.Source == null ? null
                : document.Source.ClientInfo == null ? null : document.Source.ClientInfo.DisplayName;
            return string.IsNullOrEmpty(displayName) ? document?.RootNode?.Text : displayName;
        }

        void comparer_StateDetailChanged(object sender, EventArgs e)
        {
            EasyComparer comp = sender as EasyComparer;
            if (comp != null)
            {
                labelXComp1.Text = comp.StateInfo;
            }
        }

        void comparer_StateInfoChanged(object sender, EventArgs e)
        {
            EasyComparer comp = sender as EasyComparer;
            if (comp != null)
            {
                labelXComp2.Text = comp.StateDetail;
            }
        }

        void RunSetupWizard(bool isFirstRun=false)
        {
            var frm = new FrmSetupWizard(styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark);
            frm.Load(WcR2Config.Default, CharaSimConfig.Default);
            frm.isFirstRun = isFirstRun;
            if (frm.ShowDialog() == DialogResult.OK)
            {
                frm.Save(WcR2Config.Default, CharaSimConfig.Default);
                ConfigManager.Save();
                UpdateWzLoadingSettings();
                UpdateTranslateSettings();
                UpdateCharaSimSettings();
            }
        }

        private void buttonItemAbout_Click(object sender, EventArgs e)
        {
            new FrmAbout(styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark).ShowDialog();
        }

        private void btnRootNode_Click(object sender, EventArgs e)
        {
            clbRootNode.Visible = !clbRootNode.Visible;
            btnSelectDeselectAllNode.Visible = !btnSelectDeselectAllNode.Visible;
            btnReverseNodeSelection.Visible = !btnReverseNodeSelection.Visible;
        }

        private void btnMusicChannel_Click(object sender, EventArgs e)
        {
            for (int i = 0; i < clbRootNode.Items.Count; i++)
            {
                bool nodeOption = new string[] { "Effect", "Map", "Sound", "String", "UI" }.Contains(clbRootNode.Items[i].ToString());
                clbRootNode.SetItemChecked(i, nodeOption);
            }
            chkOutputPng.Checked = true;
            chkResolvePngLink.Checked = true;
            chkOutputAddedImg.Checked = true;
            chkOutputRemovedImg.Checked = true;
            chkOutputSkillTooltip.Checked = false;
            chkOutputEqpTooltip.Checked = false;
            chkOutputItemTooltip.Checked = false;
            chkOutputMapTooltip.Checked = true;
            chkOutputMobTooltip.Checked = false;
            chkOutputNpcTooltip.Checked = false;
            chkOutputQuestTooltip.Checked = false;
            chkOutputAchvTooltip.Checked = false;
            chkOutputChairAndRidingMount.Checked = false;
            chkShowObjectID.Checked = true;
            chkShowChangeType.Checked = true;
            chkShowPrice.Checked = true;
            chkShowLinkedTamingMob.Checked = false;
            chkSkipKMSContent.Checked = false;
        }

        private Wz_Type ParseWzTypeManually(string baseDir)
        {
            switch (baseDir)
            {
                case "Character":
                    return Wz_Type.Character;
                case "DataMap":
                    return Wz_Type.DataMap;
                case "Effect":
                    return Wz_Type.Effect;
                case "Etc":
                    return Wz_Type.Etc;
                case "Item":
                    return Wz_Type.Item;
                case "Language":
                    return Wz_Type.Language;
                case "Map":
                    return Wz_Type.Map;
                case "Mob":
                    return Wz_Type.Mob;
                case "Morph":
                    return Wz_Type.Morph;
                case "Npc":
                    return Wz_Type.Npc;
                case "Quest":
                    return Wz_Type.Quest;
                case "Reactor":
                    return Wz_Type.Reactor;
                case "Skill":
                    return Wz_Type.Skill;
                case "Sound":
                    return Wz_Type.Sound;
                case "String":
                    return Wz_Type.String;
                case "TamingMob":
                    return Wz_Type.TamingMob;
                case "UI":
                    return Wz_Type.UI;
                default:
                    return Wz_Type.Unknown;
            }
        }

        private void btnSkillChangeInfo_Click(object sender, EventArgs e)
        {
            for (int i = 0; i < clbRootNode.Items.Count; i++)
            {
                bool nodeOption = new string[] { "Skill", "String" }.Contains(clbRootNode.Items[i].ToString());
                clbRootNode.SetItemChecked(i, nodeOption);
            }
            chkOutputPng.Checked = true;
            chkResolvePngLink.Checked = true;
            chkOutputAddedImg.Checked = true;
            chkOutputRemovedImg.Checked = true;
            chkOutputSkillTooltip.Checked = true;
            chkOutputEqpTooltip.Checked = false;
            chkOutputItemTooltip.Checked = false;
            chkOutputMapTooltip.Checked = false;
            chkOutputMobTooltip.Checked = false;
            chkOutputNpcTooltip.Checked = false;
            chkOutputQuestTooltip.Checked = false;
            chkOutputAchvTooltip.Checked = false;
            chkOutputChairAndRidingMount.Checked = false;
            chkShowObjectID.Checked = true;
            chkShowChangeType.Checked = true;
            chkShowPrice.Checked = true;
            chkShowLinkedTamingMob.Checked = false;
            chkSkipKMSContent.Checked = false;
        }

        private void btnNewItemNews_Click(object sender, EventArgs e)
        {
            for (int i = 0; i < clbRootNode.Items.Count; i++)
            {
                bool nodeOption = new string[] { "Character", "Effect", "Item", "Map", "String", "UI" }.Contains(clbRootNode.Items[i].ToString());
                clbRootNode.SetItemChecked(i, nodeOption);
            }
            chkOutputPng.Checked = true;
            chkResolvePngLink.Checked = true;
            chkOutputAddedImg.Checked = true;
            chkOutputRemovedImg.Checked = true;
            chkOutputSkillTooltip.Checked = false;
            chkOutputEqpTooltip.Checked = true;
            chkOutputItemTooltip.Checked = true;
            chkOutputMapTooltip.Checked = true;
            chkOutputMobTooltip.Checked = false;
            chkOutputNpcTooltip.Checked = false;
            chkOutputQuestTooltip.Checked = false;
            chkOutputAchvTooltip.Checked = false;
            chkOutputChairAndRidingMount.Checked = true;
            chkShowObjectID.Checked = true;
            chkShowChangeType.Checked = true;
            chkShowPrice.Checked = true;
            chkShowLinkedTamingMob.Checked = false;
            chkSkipKMSContent.Checked = false;
        }

        private void btnMapleWiki_Click(object sender, EventArgs e)
        {
            for (int i = 0; i < clbRootNode.Items.Count; i++)
            {
                clbRootNode.SetItemChecked(i, true);
            }
            chkOutputPng.Checked = true;
            chkResolvePngLink.Checked = true;
            chkOutputAddedImg.Checked = true;
            chkOutputRemovedImg.Checked = true;
            chkOutputSkillTooltip.Checked = true;
            chkOutputEqpTooltip.Checked = true;
            chkOutputItemTooltip.Checked = true;
            chkOutputMapTooltip.Checked = true;
            chkOutputMobTooltip.Checked = true;
            chkOutputNpcTooltip.Checked = true;
            chkOutputQuestTooltip.Checked = true;
            chkOutputAchvTooltip.Checked = true;
            chkOutputChairAndRidingMount.Checked = true;
            chkShowObjectID.Checked = true;
            chkShowChangeType.Checked = true;
            chkShowPrice.Checked = true;
            chkShowLinkedTamingMob.Checked = true;
            chkSkipKMSContent.Checked = false;
        }

        private void btnSelectDeselectAllNode_Click(object sender, EventArgs e)
        {
            bool selectAll = clbRootNode.CheckedItems.Count < clbRootNode.Items.Count;
            for (int i = 0; i < clbRootNode.Items.Count; i++)
            {
                clbRootNode.SetItemChecked(i, selectAll);
            }
        }

        private void btnReverseNodeSelection_Click(object sender, EventArgs e)
        {
            for (int i = 0; i < clbRootNode.Items.Count; i++)
            {
                clbRootNode.SetItemChecked(i, !clbRootNode.GetItemChecked(i));
            }
        }

        private async void btnExportSkill_Click(object sender, EventArgs e)
        {
            FolderBrowserDialog dlg = new FolderBrowserDialog();
            dlg.Description = "エクスポート先のフォルダーを選択します。";
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                btnExportSkill.Enabled = false;
                labelX2.Text = "エクスポート中";
                System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();

                await Task.Run(() =>
                {
                    sw.Start();
                    if (!this.stringLinker.HasValues)
                        this.LoadStringLinker();

                    DBConnection conn = new DBConnection(this.stringLinker);
                    DataSet ds = conn.GenerateSkillTable();
                    foreach (DataTable dt in ds.Tables)
                    {
                        FileStream fs = new FileStream(Path.Combine(dlg.SelectedPath, dt.TableName + ".csv"), FileMode.Create);
                        StreamWriter sw = new StreamWriter(fs, Encoding.UTF8);
                        conn.OutputCsv(sw, dt);
                        sw.Close();
                        fs.Dispose();
                    }
                    stringLinker.StringMob.TryGetValue(100000, out var sr);
                    if (sr != null)
                    {
                        string langcode = "qps-ploc";
                        switch (sr.Name)
                        {
                            case "Snail":
                                langcode = "en";
                                break;
                            case "蜗牛":
                                langcode = "zh-CN";
                                break;
                            case "달팽이":
                                langcode = "ko";
                                break;
                            case "嫩寶":
                                langcode = "zh-TW";
                                break;
                            case "デンデン":
                                langcode = "ja";
                                break;
                        }
                        if (Directory.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TranslationCache")))
                        {
                            Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TranslationCache"));
                        }
                        if (File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TranslationCache", String.Format("ms_skill_{0}.csv", langcode))))
                        {
                            File.Delete(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TranslationCache", String.Format("ms_skill_{0}.csv", langcode)));
                        }
                        File.Copy(Path.Combine(dlg.SelectedPath, "ms_skill.csv"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TranslationCache", String.Format("ms_skill_{0}.csv", langcode)));
                    }
                });
                sw.Stop();
                btnExportSkill.Enabled = true;
                labelX2.Text = "エクスポート完了。時間が経過した：" + sw.Elapsed.ToString();
                labelItemStatus.Text = "エクスポートされた: " + dlg.SelectedPath;
            }
        }

        private async void btnPetEquipExport_Click(object sender, EventArgs e)
        {
            if (PluginManager.FindWz(Wz_Type.Base) == null)
            {
                ToastNotification.Show(this, $"エラー: Base.wz ファイルを開けませんでした。", null, 2000, eToastGlowColor.Red, eToastPosition.TopCenter);
                return;
            }
            if (openedWz.Count > 1)
            {
                ToastNotification.Show(this, $"エラー: この機能を使用する前に、Base.wz を1つだけ開いてください。", null, 4000, eToastGlowColor.Red, eToastPosition.TopCenter);
                return;
            }
            FolderBrowserDialog dlg = new FolderBrowserDialog();
            dlg.Description = "エクスポート先のフォルダーを選択します。";
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                btnPetEquipExport.Enabled = false;
                labelX2.Text = "エクスポート中";
                System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();
                await Task.Run(() =>
                {
                    sw.Start();
                    if (!this.stringLinker.HasValues)
                        this.LoadStringLinker();

                    CharaSimLoader.LoadPetEquipInfoIfEmpty();

                    SortedDictionary<int, List<int>> petToEquip = new SortedDictionary<int, List<int>>();

                    foreach (var i in CharaSimLoader.LoadedPetEquipInfo.Keys)
                    {
                        List<int> applicablePets = CharaSimLoader.LoadedPetEquipInfo[i];
                        foreach (var j in applicablePets)
                        {
                            if (!petToEquip.ContainsKey(j)) petToEquip[j] = new List<int>();
                            petToEquip[j].Add(i);
                        }
                    }

                    JObject root = new JObject();
                    foreach (var pet in petToEquip)
                    {
                        int petId = pet.Key;
                        StringResult sr;
                        if (this.stringLinker == null || !this.stringLinker.StringItem.TryGetValue(petId, out sr))
                        {
                            sr = new StringResult();
                            sr.Name = "(null)";
                        }

                        var petEquips = new Dictionary<int, string>();

                        foreach (var i in pet.Value)
                        {
                            StringResult sr2;
                            if (this.stringLinker == null || !this.stringLinker.StringEqp.TryGetValue(i, out sr2))
                            {
                                sr2 = new StringResult();
                                sr2.Name = "(null)";
                            }
                            petEquips.Add(i, sr2.Name);
                        }

                        var equipsObj = new JObject(); 
                        foreach (var eq in petEquips)
                            equipsObj[eq.Key.ToString()] = eq.Value;

                        var petObj = new JObject
                        {
                            ["name"] = sr.Name,
                            ["petEquips"] = equipsObj
                        };
                        root[petId.ToString()] = petObj;
                    }
                    File.WriteAllText(Path.Combine(dlg.SelectedPath, "petToEquip.json"), root.ToString());
                });
                sw.Stop();
                btnPetEquipExport.Enabled = true;
                labelX2.Text = "エクスポート完了。時間が経過した：" + sw.Elapsed.ToString();
                labelItemStatus.Text = "エクスポートされた: " + dlg.SelectedPath;
            }
        }

        private async void btnSkillTooltipExport_Click(object sender, EventArgs e)
        {
            if (PluginManager.FindWz(Wz_Type.Base) == null)
            {
                ToastNotification.Show(this, $"エラー: Base.wz ファイルを開けませんでした。", null, 2000, eToastGlowColor.Red, eToastPosition.TopCenter);
                return;
            }
            if (openedWz.Count > 1)
            {
                ToastNotification.Show(this, $"エラー: この機能を使用する前に、Base.wz を1つだけ開いてください。", null, 4000, eToastGlowColor.Red, eToastPosition.TopCenter);
                return;
            }
            using (FrmSkillTooltipExport frm = new FrmSkillTooltipExport(styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark))
            {
                frm.skillNode = PluginManager.FindWz(Wz_Type.Skill);
                if (frm.ShowDialog() == DialogResult.OK)
                {
                    var Setting = CharaSimConfig.Default;
                    List<int> selectedJob = frm.SelectedJobCodes;
                    bool doRoguelikePharaoh = selectedJob.Contains(99990000);
                    bool doRedmoon = selectedJob.Contains(99990001);
                    bool doGuildCastleGuildResearch = selectedJob.Contains(99990100);
                    bool doGuildCastlePersonalResearch = selectedJob.Contains(99990101);
                    string exportedFolder = frm.ExportFolderPath;
                    labelX2.Text = "エクスポート中";
                    System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();
                    try
                    {
                        sw.Start();
                        btnSkillTooltipExport.Enabled = false;
                        await Task.Run(() =>
                        {
                            if (!this.stringLinker.HasValues)
                                this.LoadStringLinker();

                            // Initialize VCore Dictionary
                            Dictionary<int, List<int>> FifthJobSkillToJobID = new Dictionary<int, List<int>>();
                            Wz_Node vCoreData = PluginManager.FindWz("Etc\\VCore.img\\CoreData") ?? PluginManager.FindWz("Etc\\VCore.img\\vSkill\\CoreData");
                            if (vCoreData != null)
                            {
                                foreach (Wz_Node data in vCoreData.Nodes)
                                {
                                    Wz_Node connectSkill = data.FindNodeByPath("connectSkill").ResolveUol();
                                    Wz_Node jobIDValue = data.FindNodeByPath("job").ResolveUol();
                                    List<int> applicableJobID = new List<int>();
                                    foreach (Wz_Node jobID in jobIDValue.Nodes)
                                    {
                                        applicableJobID.Add(jobID.GetValueEx<int>(0));
                                    }
                                    if (connectSkill == null)
                                    {
                                        int skillIDValue = data.FindNodeByPath("spCoreOption\\effect\\skill_id").ResolveUol().GetValueEx<int>(0);
                                        if (!FifthJobSkillToJobID.ContainsKey(skillIDValue)) FifthJobSkillToJobID.Add(skillIDValue, [0]);
                                    }
                                    else
                                    {
                                        foreach (Wz_Node skillID in connectSkill.Nodes)
                                        {
                                            int skillIDValue = skillID.GetValueEx<int>(0);
                                            if (skillIDValue > 0 && !FifthJobSkillToJobID.ContainsKey(skillIDValue))
                                            {
                                                FifthJobSkillToJobID.Add(skillIDValue, applicableJobID);
                                            }
                                        }
                                    }
                                }
                            }
                            SkillTooltipRender2 tooltip = new SkillTooltipRender2();
                            tooltip.StringLinker = this.stringLinker;
                            tooltip.ShowObjectID = Setting.Skill.ShowID;
                            tooltip.ShowDelay = Setting.Skill.ShowDelay;
                            tooltip.IgnoreEvalError = Setting.Skill.IgnoreEvalError;
                            tooltip.Enable22AniStyle = Setting.Enable22AniStyle;
                            foreach (var i in selectedJob)
                            {
                                var jobImg = PluginManager.FindWz($"Skill\\{i:D3}.img\\skill");
                                if (jobImg == null)
                                {
                                    continue;
                                }
                                foreach (var j in jobImg.Nodes)
                                {
                                    StringResult sr;
                                    string skillName;
                                    if (tooltip.StringLinker == null || !tooltip.StringLinker.StringSkill.TryGetValue(int.Parse(j.Text), out sr))
                                    {
                                        sr = new StringResultSkill();
                                        sr.Name = "未知のスキル";
                                    }
                                    skillName = sr.Name;
                                    labelX2.Text = string.Format("エクスポート中：{0} - {1}", j.Text, skillName);
                                    Skill skill = Skill.CreateFromNode(j, PluginManager.FindWz, PluginManager.FindWz);
                                    bool isPerJobSkill = false;
                                    if (skill != null)
                                    {
                                        skill.Level = skill.MaxLevel;
                                        tooltip.Skill = skill;
                                        isPerJobSkill = skill.PerJobAttackInfo.Count > 0;
                                    }
                                    else
                                    {
                                        continue;
                                    }
                                    if (isPerJobSkill)
                                    {
                                        for (int jobIndex = 0; jobIndex < skill.PerJobAttackInfo.Count; jobIndex++)
                                        {
                                            skill.PerJobIndex = jobIndex;
                                            Bitmap resultImage = tooltip.Render();
                                            int jobID = skill.PerJobAttackInfo.Keys.ToList()[jobIndex];
                                            string categoryPath = ItemStringHelper.GetJobName((i / 10000) == 5 ? jobID + 2 : jobID) ?? ItemStringHelper.GetJobName((i / 10000) == 5 ? jobID + 3 : jobID) ?? ItemStringHelper.GetJobName(jobID) ?? "その他";
                                            if (!Directory.Exists(Path.Combine(exportedFolder, categoryPath)))
                                            {
                                                Directory.CreateDirectory(Path.Combine(exportedFolder, categoryPath));
                                            }
                                            string imageName = Path.Combine(exportedFolder, categoryPath, "スキル_" + j.Text + "_" + RemoveInvalidFileNameChars(skillName) + ".png");
                                            if (File.Exists(imageName)) File.Delete(imageName);
                                            resultImage.Save(imageName, System.Drawing.Imaging.ImageFormat.Png);
                                            resultImage.Dispose();
                                        }
                                    }
                                    else
                                    {
                                        Bitmap resultImage = tooltip.Render();
                                        string categoryPath = "";
                                        if (FifthJobSkillToJobID.ContainsKey(int.Parse(j.Text)))
                                        {
                                            categoryPath = ItemStringHelper.GetFifthJobName(int.Parse(j.Text), FifthJobSkillToJobID[int.Parse(j.Text)]);
                                        }
                                        else
                                        {
                                            categoryPath = ItemStringHelper.GetJobName(i) ?? "その他";
                                        }
                                        if (!Directory.Exists(Path.Combine(exportedFolder, categoryPath)))
                                        {
                                            Directory.CreateDirectory(Path.Combine(exportedFolder, categoryPath));
                                        }
                                        string imageName = Path.Combine(exportedFolder, categoryPath, "スキル_" + j.Text + "_" + RemoveInvalidFileNameChars(skillName) + ".png");
                                        if (File.Exists(imageName)) File.Delete(imageName);
                                        resultImage.Save(imageName, System.Drawing.Imaging.ImageFormat.Png);
                                        resultImage.Dispose();
                                    }
                                }
                                if (FifthJobSkillToJobID.Count > 0)
                                {
                                    foreach (var kvp in FifthJobSkillToJobID)
                                    {
                                        if (kvp.Value.Contains(i))
                                        {
                                            var skillNode = PluginManager.FindWz($"Skill\\{kvp.Key / 10000}.img\\skill\\{kvp.Key}");
                                            if (skillNode == null)
                                            {
                                                continue;
                                            }
                                            StringResult sr;
                                            string skillName;
                                            if (tooltip.StringLinker == null || !tooltip.StringLinker.StringSkill.TryGetValue(int.Parse(skillNode.Text), out sr))
                                            {
                                                sr = new StringResultSkill();
                                                sr.Name = "未知のスキル";
                                            }
                                            skillName = sr.Name;
                                            labelX2.Text = string.Format("エクスポート中：{0} - {1}", skillNode.Text, skillName);
                                            Skill skill = Skill.CreateFromNode(skillNode, PluginManager.FindWz, PluginManager.FindWz);
                                            if (skill != null)
                                            {
                                                skill.Level = skill.MaxLevel;
                                                tooltip.Skill = skill;
                                            }
                                            else
                                            {
                                                continue;
                                            }
                                            Bitmap resultImage = tooltip.Render();
                                            string categoryPath = ItemStringHelper.GetFifthJobName(kvp.Key, kvp.Value) ?? "その他";
                                            if (!Directory.Exists(Path.Combine(exportedFolder, categoryPath)))
                                            {
                                                Directory.CreateDirectory(Path.Combine(exportedFolder, categoryPath));
                                            }
                                            string imageName = Path.Combine(exportedFolder, categoryPath, "スキル_" + skillNode.Text + "_" + RemoveInvalidFileNameChars(skillName) + ".png");
                                            if (File.Exists(imageName)) File.Delete(imageName);
                                            resultImage.Save(imageName, System.Drawing.Imaging.ImageFormat.Png);
                                            resultImage.Dispose();
                                        }
                                    }
                                }
                            }
                            if (doRoguelikePharaoh)
                            {
                                var jobImg = PluginManager.FindWz($"Skill\\Roguelike\\Skill");
                                if (jobImg != null)
                                {
                                    foreach (var i in jobImg.Nodes)
                                    {
                                        StringResult sr;
                                        string skillName;
                                        Wz_Image image;
                                        if ((image = i.GetValue<Wz_Image>()) == null || !image.TryExtract())
                                            return;
                                        if (tooltip.StringLinker == null || !tooltip.StringLinker.StringRoguelikeSkill.TryGetValue(int.Parse(i.Text.Replace(".img", "")), out sr))
                                        {
                                            sr = new StringResultSkill();
                                            sr.Name = "未知のスキル";
                                        }
                                        skillName = sr.Name;
                                        labelX2.Text = string.Format("エクスポート中：{0} - {1}", i.Text.Replace(".img", ""), skillName);
                                        Skill skill = Skill.CreateFromNode(image.Node, PluginManager.FindWz, PluginManager.FindWz);
                                        if (skill != null)
                                        {
                                            skill.Level = skill.MaxLevel;
                                            tooltip.Skill = skill;
                                        }
                                        else
                                        {
                                            continue;
                                        }
                                        Bitmap resultImage = tooltip.Render();
                                        string categoryPath = "ローグライクスキル(ファラオの宝物)";
                                        if (!Directory.Exists(Path.Combine(exportedFolder, categoryPath)))
                                        {
                                            Directory.CreateDirectory(Path.Combine(exportedFolder, categoryPath));
                                        }
                                        string imageName = Path.Combine(exportedFolder, categoryPath, "スキル_" + i.Text.Replace(".img", "") + "_" + RemoveInvalidFileNameChars(skillName) + ".png");
                                        if (File.Exists(imageName)) File.Delete(imageName);
                                        resultImage.Save(imageName, System.Drawing.Imaging.ImageFormat.Png);
                                        resultImage.Dispose();
                                    }
                                }
                            }
                            if (doRedmoon)
                            {
                                var jobImg = PluginManager.FindWz($"Skill\\Roguelike\\Skill\\Redmoon");
                                if (jobImg != null)
                                {
                                    foreach (var i in jobImg.Nodes)
                                    {
                                        StringResult sr;
                                        string skillName;
                                        Wz_Image image;
                                        if ((image = i.GetValue<Wz_Image>()) == null || !image.TryExtract())
                                            continue;
                                        if (tooltip.StringLinker == null || !tooltip.StringLinker.StringRoguelikeSkill.TryGetValue(int.Parse(i.Text.Replace(".img", "")), out sr))
                                        {
                                            sr = new StringResultSkill();
                                            sr.Name = "未知のスキル";
                                        }
                                        skillName = sr.Name;
                                        labelX2.Text = string.Format("エクスポート中：{0} - {1}", i.Text.Replace(".img", ""), skillName);
                                        Skill skill = Skill.CreateFromNode(image.Node, PluginManager.FindWz, PluginManager.FindWz);
                                        if (skill != null)
                                        {
                                            skill.Level = skill.MaxLevel;
                                            tooltip.Skill = skill;
                                        }
                                        else
                                        {
                                            continue;
                                        }
                                        Bitmap resultImage = tooltip.Render();
                                        string categoryPath = "ローグライクスキル(紅き月の森)";
                                        if (!Directory.Exists(Path.Combine(exportedFolder, categoryPath)))
                                        {
                                            Directory.CreateDirectory(Path.Combine(exportedFolder, categoryPath));
                                        }
                                        string imageName = Path.Combine(exportedFolder, categoryPath, "スキル_" + i.Text.Replace(".img", "") + "_" + RemoveInvalidFileNameChars(skillName) + ".png");
                                        if (File.Exists(imageName)) File.Delete(imageName);
                                        resultImage.Save(imageName, System.Drawing.Imaging.ImageFormat.Png);
                                        resultImage.Dispose();
                                    }
                                }
                            }
                            if (doGuildCastleGuildResearch)
                            {
                                var jobImg = PluginManager.FindWz($"Etc\\GuildCastle.img\\ResearchList\\Guild");
                                if (jobImg != null)
                                {
                                    foreach (var i in jobImg.Nodes)
                                    {
                                        StringResult sr;
                                        string skillName;
                                        if (tooltip.StringLinker == null || !tooltip.StringLinker.StringGuildCastleGuildResearch.TryGetValue(int.Parse(i.Text.Replace(".img", "")), out sr))
                                        {
                                            sr = new StringResultSkill();
                                            sr.Name = "未知の研究";
                                        }
                                        skillName = sr.Name;
                                        labelX2.Text = string.Format("エクスポート中：{0} - {1}", i.Text.Replace(".img", ""), skillName);
                                        Skill skill = Skill.CreateFromNode(i, PluginManager.FindWz, PluginManager.FindWz);
                                        if (skill != null)
                                        {
                                            skill.Level = skill.MaxLevel;
                                            tooltip.Skill = skill;
                                        }
                                        else
                                        {
                                            continue;
                                        }
                                        Bitmap resultImage = tooltip.Render();
                                        string categoryPath = "ギルド城研究(共同研究)";
                                        if (!Directory.Exists(Path.Combine(exportedFolder, categoryPath)))
                                        {
                                            Directory.CreateDirectory(Path.Combine(exportedFolder, categoryPath));
                                        }
                                        string imageName = Path.Combine(exportedFolder, categoryPath, "研究_" + i.Text.Replace(".img", "") + "_" + RemoveInvalidFileNameChars(skillName) + ".png");
                                        if (File.Exists(imageName)) File.Delete(imageName);
                                        resultImage.Save(imageName, System.Drawing.Imaging.ImageFormat.Png);
                                        resultImage.Dispose();
                                    }
                                }
                            }
                            if (doGuildCastlePersonalResearch)
                            {
                                var jobImg = PluginManager.FindWz($"Etc\\GuildCastle.img\\ResearchList\\Personal");
                                if (jobImg != null)
                                {
                                    foreach (var i in jobImg.Nodes)
                                    {
                                        StringResult sr;
                                        string skillName;
                                        if (tooltip.StringLinker == null || !tooltip.StringLinker.StringGuildCastlePersonalResearch.TryGetValue(int.Parse(i.Text.Replace(".img", "")), out sr))
                                        {
                                            sr = new StringResultSkill();
                                            sr.Name = "未知の研究";
                                        }
                                        skillName = sr.Name;
                                        labelX2.Text = string.Format("エクスポート中：{0} - {1}", i.Text.Replace(".img", ""), skillName);
                                        Skill skill = Skill.CreateFromNode(i, PluginManager.FindWz, PluginManager.FindWz);
                                        if (skill != null)
                                        {
                                            skill.Level = skill.MaxLevel;
                                            tooltip.Skill = skill;
                                        }
                                        else
                                        {
                                            continue;
                                        }
                                        Bitmap resultImage = tooltip.Render();
                                        string categoryPath = "ギルド城研究(個人研究)";
                                        if (!Directory.Exists(Path.Combine(exportedFolder, categoryPath)))
                                        {
                                            Directory.CreateDirectory(Path.Combine(exportedFolder, categoryPath));
                                        }
                                        string imageName = Path.Combine(exportedFolder, categoryPath, "研究_" + i.Text.Replace(".img", "") + "_" + RemoveInvalidFileNameChars(skillName) + ".png");
                                        if (File.Exists(imageName)) File.Delete(imageName);
                                        resultImage.Save(imageName, System.Drawing.Imaging.ImageFormat.Png);
                                        resultImage.Dispose();
                                    }
                                }
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        MessageBoxEx.Show(ex.ToString(), LocalizedString_JP.COMMON_ERROR);
                    }
                    finally
                    {
                        sw.Stop();
                        btnSkillTooltipExport.Enabled = true;
                        labelX2.Text = "エクスポート完了。時間が経過した：" + sw.Elapsed.ToString();
                    }
                    labelItemStatus.Text = "エクスポートされた: " + exportedFolder;

                }
            }
        }

        private void btnCustomCSS_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            var Setting = CustomCSSConfig.Default;
            using (FrmCustomCSS frm = new FrmCustomCSS(styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark))
            {
                frm.LoadConfig(Setting);
                if (frm.ShowDialog() == DialogResult.OK)
                {
                    frm.SaveConfig(Setting);
                    ConfigManager.Save();
                }
            }
        }

        /// <summary>
        /// Gets the avatar code used for the chair / riding mount output. Falls back to the default when unset.
        /// </summary>
        private string GetEasyCompareAvatarCode()
        {
            string code = WcR2Config.Default.EasyCompareAvatarCode;
            return string.IsNullOrEmpty(code) ? EasyComparer.DefaultAvatarCode : code;
        }

        private void btnAvatarCode_Click(object sender, EventArgs e)
        {
            using (FrmAvatarCode frm = new FrmAvatarCode(styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark))
            {
                frm.CodeText = GetEasyCompareAvatarCode();
                if (frm.ShowDialog() == DialogResult.OK)
                {
                    ConfigManager.Reload();
                    WcR2Config.Default.EasyCompareAvatarCode = frm.CodeText;
                    ConfigManager.Save();
                }
            }
        }

        private void chkOutputChairAndRidingMount_CheckedChanged(object sender, EventArgs e)
        {
            btnAvatarCode.Enabled = chkOutputChairAndRidingMount.Checked;
        }

        private void btnExportSkillOption_Click(object sender, EventArgs e)
        {
            FolderBrowserDialog dlg = new FolderBrowserDialog();
            dlg.Description = "エクスポート先のフォルダーを選択します。";
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                if (!this.stringLinker.HasValues)
                    this.LoadStringLinker();

                DBConnection conn = new DBConnection(this.stringLinker);
                conn.ExportSkillOption(dlg.SelectedPath);
                MessageBoxEx.Show("エクスポート完了。");
            }
        }

        private void buttonItemAutoQuickView_Click(object sender, EventArgs e)
        {
            ConfigManager.Reload();
            CharaSimConfig.Default.AutoQuickView = buttonItemAutoQuickView.Checked;
            ConfigManager.Save();
        }

        private void panelExLeft_SizeChanged(object sender, EventArgs e)
        {
            if (this.WindowState != FormWindowState.Minimized)
            {
                if (panelExLeft.Tag is int)
                {
                    int oldHeight = (int)panelExLeft.Tag;
                    advTree1.Height = (int)(1.0 * advTree1.Height / oldHeight * panelExLeft.Height);
                }
                panelExLeft.Tag = panelExLeft.Height;
            }
        }

        private void buttonItem1_Click(object sender, EventArgs e)
        {
#if NET6_0_OR_GREATER
            Process.Start(new ProcessStartInfo
            {
                UseShellExecute = true,
                FileName = "https://github.com/HikariCalyx/WzComparerR2-JMS/issues",
            });
#else
            Process.Start("https://github.com/HikariCalyx/WzComparerR2-JMS/issues");
#endif
        }

        private void btnSetupWizard_Click(object sender, EventArgs e)
        {
            RunSetupWizard();
        }

        private void btnDiscordServer_Click(object sender, EventArgs e)
        {
#if NET6_0_OR_GREATER
            Process.Start(new ProcessStartInfo
            {
                UseShellExecute = true,
                FileName = "https://api.hikaricalyx.com/WcR2-JMS/v1/DiscordInvitation",
            });
#else
            Process.Start("https://api.hikaricalyx.com/WcR2-JMS/v1/DiscordInvitation");
#endif
        }


        private void labelItemStatus_TextChanged(object sender, EventArgs e)
        {
            ribbonBar2.RecalcLayout();
        }

        private void btnNodeBack_Click(object sender, EventArgs e)
        {

        }

        private void btnNodeForward_Click(object sender, EventArgs e)
        {

        }

        private void buttonItemUpdate_Click(object sender, EventArgs e)
        {
            var frm = new FrmUpdater(new Updater(), styleManager1.ManagerStyle == eStyle.VisualStudio2012Dark);
            frm.LoadConfig(WcR2Config.Default);
            frm.ShowDialog();
        }

        private void btnItemOptions_Click(object sender, System.EventArgs e)
        {
            var frm = new FrmOptions();
            frm.Load(WcR2Config.Default);
            if (frm.ShowDialog() == DialogResult.OK)
            {
                ConfigManager.Reload();
                frm.Save(WcR2Config.Default);
                ConfigManager.Save();
                UpdateWzLoadingSettings();
                UpdateTranslateSettings();
                UpdateDiscordConfig();
            }
        }
        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            foreach (Form form in Application.OpenForms)
            {
                if (form is FrmPatcher && !form.IsDisposed)
                {
                    form.Show();
                    form.BringToFront();
                    MessageBoxEx.Show(this, "終了する前にゲームパッチャーを閉じてください。", "注意", MessageBoxButtons.OK);
                    e.Cancel = true;
                    return;
                }
            }
            if (compareThread != null)
            {
                if (DialogResult.Yes == MessageBoxEx.Show(this, "比較が進行中です。 中絶しますか?", "注意", MessageBoxButtons.YesNo))
                {
                    compareThread.Interrupt();
                    compareThread = null;
                    GC.Collect();
                    e.Cancel = true;
                    return;
                }
                else
                {
                    e.Cancel = true;
                    return;
                }
            }
            DialogResult result = MessageBoxEx.Show(this, "終了しますか?", "確認", MessageBoxButtons.YesNo);
            if (result == DialogResult.Yes)
            {
                e.Cancel = false;  //点击OK
            }
            else
            {
                e.Cancel = true;
            }
        }

        private async void MainForm_Shown(object sender, EventArgs e)
        {
            // Run Setup Wizard
            if (!WcR2Config.Default.IsSetupWizardCompleted)
            {
                RunSetupWizard(true);
                ConfigManager.Reload();
                WcR2Config.Default.IsSetupWizardCompleted = true;
                ConfigManager.Save();
            }
            await this.AutomaticCheckUpdate();
        }

        private void buttomItem13_FormClosing(object sender, EventArgs e)
        {
            this.Close();
        }

        private static bool IsUriSchemeRegistered(string scheme)
        {
            string registryKey = $@"HKEY_CLASSES_ROOT\{scheme}";
            object keyValue = Registry.GetValue(registryKey, "", null);
            return keyValue != null;
        }

        private static string RemoveInvalidFileNameChars(string fileName)
        {
            if (String.IsNullOrEmpty(fileName)) return "未知";
            string invalidChars = new string(System.IO.Path.GetInvalidFileNameChars());
            string regexPattern = $"[{Regex.Escape(invalidChars)}]";
            return Regex.Replace(fileName, regexPattern, "_");
        }
        
        private void colorPickerPicBoxBgColor_SelectedColorChanged(object sender, EventArgs e)
        {
            this.pictureBoxEx1.BackColor = ((ColorPickerDropDown)sender).SelectedColor;
        }
    }

    #region 内部用扩展方法
    internal static partial class Ext
    {
        public static Wz_Node AsWzNode(this Node node)
        {
            return (node?.Tag as WeakReference)?.Target as Wz_Node;
        }

        public static void ClearLayoutCellInfo(this AdvTree advTree)
        {
            var bindingPrivateField = BindingFlags.NonPublic | BindingFlags.Instance;
            {
                var field1 = advTree.GetType().GetField("Ֆ", bindingPrivateField);
                var obj1 = field1.GetValue(advTree);
                if (obj1 != null)
                {
                    var field2 = obj1.GetType().BaseType.GetField("ӹ", bindingPrivateField);
                    var obj2 = field2.GetValue(obj1);
                    if (obj2 != null)
                    {
                        var field3 = obj2.GetType().GetField("ܦ", bindingPrivateField);
                        var obj3 = field3.GetValue(obj2);
                        if (obj3 != null)
                        {
                            field3.SetValue(obj2, null);
                        }
                    }
                }
            }
            {
                var display = advTree.NodeDisplay as NodeTreeDisplay;
                if (display != null)
                {
                    var field4 = display.GetType().GetField("☼", bindingPrivateField);
                    var obj4 = field4.GetValue(display) as NodeCellRendererEventArgs;
                    if (obj4 != null)
                    {
                        obj4.Node = null;
                        obj4.Cell = null;
                    }
                }
            }
        }
    }
    #endregion
}

