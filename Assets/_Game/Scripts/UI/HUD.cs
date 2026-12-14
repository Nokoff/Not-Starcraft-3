using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace OpenSC3
{
    /// <summary>
    /// Builds and drives the in-game UI at runtime: resource bar, selection panel with train buttons,
    /// health bars, messages and the end-of-match banner.
    /// </summary>
    [DefaultExecutionOrder(-50)] // read Esc before the selection controller uses it to cancel placement
    public class HUD : MonoBehaviour
    {
        static readonly Color PanelColor = new(0.06f, 0.07f, 0.09f, 0.82f);
        static readonly Color TextColor = new(0.92f, 0.93f, 0.95f);
        static readonly Color MutedText = new(0.65f, 0.68f, 0.72f);
        static readonly Color CrystalColor = new(0.45f, 0.9f, 1f);
        static readonly Color WarnColor = new(1f, 0.78f, 0.35f);

        [SerializeField] SelectionController selection;

        Font font;
        Text resourceText, titleText, detailText, queueText, messageText, bannerText, helpText, modeText, clockText, idleText, tooltipText;
        RectTransform tooltip;
        GameObject idleButton;
        bool helpOpen;
        float helpAutoHide = 75f;
        readonly List<(Vector3 pos, string text, Color color, float age)> floaters = new();
        RectTransform buttonRow;
        Image queueBar;
        readonly List<(Button button, UnitData unit, Text label)> trainButtons = new();
        Building shownBuilding;
        bool shownConstructed;
        UnitData shownBuilder;
        readonly List<(Button button, BuildingData type, Text label)> buildButtons = new();
        float messageTimer;
        readonly StringBuilder sb = new();

        void Awake()
        {
            if (!selection) selection = FindAnyObjectByType<SelectionController>();
            BuildUI();
        }

        // ---------- Construction ----------

        void BuildUI()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var canvasGo = new GameObject("HUD Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)canvasGo.transform;

            if (!FindAnyObjectByType<EventSystem>())
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            // Resource bar, top right.
            var top = Panel(root, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-16, -16), new Vector2(460, 54));
            resourceText = Label(top, 26, TextAnchor.MiddleCenter, TextColor);
            resourceText.supportRichText = true;

            // Controls help, top left.
            helpText = Label(root, 16, TextAnchor.UpperLeft, MutedText);
            Place(helpText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -14), new Vector2(800, 140));
            helpText.supportRichText = true;
            SetHelp(true);

            // Match clock, top centre.
            var clockPanel = Panel(root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(130, 44));
            clockText = Label(clockPanel, 24, TextAnchor.MiddleCenter, TextColor);

            // Idle workers, under the resource bar.
            idleButton = Panel(root, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-16, -78), new Vector2(220, 40)).gameObject;
            var ib = idleButton.AddComponent<Button>();
            ib.onClick.AddListener(() => { if (selection) selection.SelectIdleWorkers(); });
            idleText = Label((RectTransform)idleButton.transform, 18, TextAnchor.MiddleCenter, WarnColor);
            idleText.raycastTarget = false;
            idleButton.SetActive(false);

            // Minimap, bottom left.
            Minimap.Create(root, selection, new Vector2(16, 16), 250f);

            // Selection panel, bottom centre.
            var bottom = Panel(root, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(980, 200));
            titleText = Label(bottom, 30, TextAnchor.UpperLeft, TextColor);
            titleText.fontStyle = FontStyle.Bold;
            Place(titleText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(22, -14), new Vector2(520, 40));
            detailText = Label(bottom, 20, TextAnchor.UpperLeft, MutedText);
            Place(detailText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(22, -58), new Vector2(520, 130));

            queueText = Label(bottom, 18, TextAnchor.UpperLeft, TextColor);
            Place(queueText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(560, -14), new Vector2(400, 26));
            var barBg = Panel(bottom, new Vector2(0, 1), new Vector2(0, 1), new Vector2(560, -44), new Vector2(400, 8), new Color(1, 1, 1, 0.12f));
            queueBar = new GameObject("Fill", typeof(Image)).GetComponent<Image>();
            queueBar.transform.SetParent(barBg, false);
            queueBar.color = CrystalColor;
            var fillRt = queueBar.rectTransform;
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = new Vector2(0, 1);
            fillRt.offsetMin = fillRt.offsetMax = Vector2.zero;
            barBg.gameObject.SetActive(false);

            buttonRow = new GameObject("Train Buttons", typeof(RectTransform), typeof(GridLayoutGroup)).GetComponent<RectTransform>();
            buttonRow.SetParent(bottom, false);
            Place(buttonRow, new Vector2(0, 1), new Vector2(0, 1), new Vector2(560, -62), new Vector2(400, 126));
            var layout = buttonRow.GetComponent<GridLayoutGroup>();
            layout.cellSize = new Vector2(94, 58);
            layout.spacing = new Vector2(8, 8);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = 4;
            layout.childAlignment = TextAnchor.UpperLeft;

            // Tooltip for the train buttons, above the panel's right side.
            tooltip = Panel(root, new Vector2(0.5f, 0), new Vector2(0, 0), new Vector2(70, 226), new Vector2(420, 150), new Color(0.04f, 0.05f, 0.07f, 0.94f));
            tooltipText = Label(tooltip, 18, TextAnchor.UpperLeft, TextColor);
            tooltipText.supportRichText = true;
            tooltipText.rectTransform.offsetMin = new Vector2(14, 10);
            tooltipText.rectTransform.offsetMax = new Vector2(-14, -10);
            tooltip.gameObject.SetActive(false);

            // Messages and banner.
            modeText = Label(root, 24, TextAnchor.MiddleCenter, WarnColor);
            Place(modeText.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 268), new Vector2(900, 34));
            messageText = Label(root, 24, TextAnchor.MiddleCenter, WarnColor);
            Place(messageText.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 232), new Vector2(900, 34));
            endDim = Overlay(root, "End Dim", 0.6f);
            endDim.GetComponent<Image>().raycastTarget = false;
            endDim.gameObject.SetActive(false);
            bannerText = Label(root, 72, TextAnchor.MiddleCenter, TextColor);
            bannerText.fontStyle = FontStyle.Bold;
            bannerText.supportRichText = true;
            Place(bannerText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(1400, 240));
            var outline = bannerText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0, 0, 0, 0.8f);
            outline.effectDistance = new Vector2(3, -3);
            bannerText.gameObject.SetActive(false);

            BuildMenus(root);
        }

        // ---------- Start screen and pause menu ----------

        RectTransform startScreen, pauseMenu, endDim;
        Text difficultyText, statsText;
        readonly List<(Button button, Difficulty level)> difficultyButtons = new();

        void BuildMenus(RectTransform root)
        {
            // Start screen.
            startScreen = Overlay(root, "Start Screen", 0.78f);
            var box = Panel(startScreen, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 560), new Color(0.05f, 0.06f, 0.08f, 0.95f));
            var title = Label(box, 84, TextAnchor.UpperCenter, TextColor);
            title.fontStyle = FontStyle.Bold;
            title.text = "OPENSC3";
            Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -34), new Vector2(700, 100));
            var tag = Label(box, 22, TextAnchor.UpperCenter, MutedText);
            tag.text = "Mine crystal, build your base, raise an army, and destroy the enemy's buildings.";
            Place(tag.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -136), new Vector2(680, 60));

            var diffLabel = Label(box, 20, TextAnchor.MiddleCenter, MutedText);
            diffLabel.text = "Difficulty";
            Place(diffLabel.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -214), new Vector2(300, 30));
            float x = -210f;
            foreach (Difficulty level in System.Enum.GetValues(typeof(Difficulty)))
            {
                var captured = level;
                var b = MenuButton(box, level.ToString(), new Vector2(x, -270), new Vector2(190, 52), () => { MatchSettings.Difficulty = captured; SoundFX.Play(Sfx.Select, 0.5f); });
                difficultyButtons.Add((b, level));
                x += 210f;
            }
            difficultyText = Label(box, 18, TextAnchor.UpperCenter, MutedText);
            Place(difficultyText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -330), new Vector2(680, 50));

            MenuButton(box, "<b>PLAY</b>", new Vector2(0, -400), new Vector2(320, 70), StartMatch, 30);
            var hint = Label(box, 16, TextAnchor.UpperCenter, MutedText);
            hint.text = "Tip: select workers and press B to build a Barracks before the first attack.";
            Place(hint.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -496), new Vector2(680, 40));
            startScreen.gameObject.SetActive(!MatchSettings.StartScreenDone);

            // Pause menu.
            pauseMenu = Overlay(root, "Pause Menu", 0.6f);
            var pbox = Panel(pauseMenu, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(460, 420), new Color(0.05f, 0.06f, 0.08f, 0.95f));
            var ptitle = Label(pbox, 48, TextAnchor.UpperCenter, TextColor);
            ptitle.fontStyle = FontStyle.Bold;
            ptitle.text = "Paused";
            Place(ptitle.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(400, 60));
            MenuButton(pbox, "Resume", new Vector2(0, -120), new Vector2(300, 58), () => SetPauseMenu(false));
            MenuButton(pbox, "Restart", new Vector2(0, -190), new Vector2(300, 58), () => GameManager.Instance.Restart());
            MenuButton(pbox, "Change difficulty", new Vector2(0, -260), new Vector2(300, 58), () =>
            {
                MatchSettings.StartScreenDone = false;
                GameManager.Instance.Restart();
            });
            MenuButton(pbox, "Quit", new Vector2(0, -330), new Vector2(300, 58), Quit);
            pauseMenu.gameObject.SetActive(false);

            // End-of-match stats, under the banner.
            statsText = Label(root, 22, TextAnchor.UpperCenter, TextColor);
            statsText.supportRichText = true;
            Place(statsText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0, -60), new Vector2(900, 200));
            statsText.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);
            statsText.gameObject.SetActive(false);
        }

        RectTransform Overlay(RectTransform root, string name, float dim)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(root, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = new Color(0.01f, 0.015f, 0.02f, dim);
            return rt;
        }

        Button MenuButton(RectTransform parent, string text, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction action, int fontSize = 22)
        {
            var go = new GameObject(text, typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            Place(rt, new Vector2(0.5f, 1), new Vector2(0.5f, 1), pos, size);
            go.GetComponent<Image>().color = new Color(0.16f, 0.2f, 0.27f, 1f);
            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1.35f, 1.35f, 1.35f);
            button.colors = colors;
            button.onClick.AddListener(action);
            var label = Label(rt, fontSize, TextAnchor.MiddleCenter, TextColor);
            label.supportRichText = true;
            label.text = text;
            return button;
        }

        void StartMatch()
        {
            MatchSettings.StartScreenDone = true;
            startScreen.gameObject.SetActive(false);
            GameManager.Instance.SetPaused(false);
            SoundFX.Play(Sfx.Ready, 0.8f);
        }

        void SetPauseMenu(bool open)
        {
            var gm = GameManager.Instance;
            if (!gm || gm.IsGameOver || startScreen.gameObject.activeSelf) return;
            pauseMenu.gameObject.SetActive(open);
            gm.SetPaused(open);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void UpdateMenus()
        {
            if (startScreen.gameObject.activeSelf)
            {
                foreach (var (button, level) in difficultyButtons)
                    button.GetComponent<Image>().color = level == MatchSettings.Difficulty
                        ? new Color(0.22f, 0.42f, 0.3f, 1f) : new Color(0.16f, 0.2f, 0.27f, 1f);
                difficultyText.text = MatchSettings.Difficulty switch
                {
                    Difficulty.Easy => "The enemy mines slower and attacks later with smaller waves.",
                    Difficulty.Hard => "The enemy mines faster and attacks sooner with bigger waves.",
                    _ => "A fair fight. The first enemy wave arrives around 4:00.",
                };
                var kb0 = Keyboard.current;
                if (kb0 != null && (kb0.enterKey.wasPressedThisFrame || kb0.spaceKey.wasPressedThisFrame)) StartMatch();
                return;
            }
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && !(selection && (selection.Placing || selection.AttackMode)))
                SetPauseMenu(!pauseMenu.gameObject.activeSelf);
        }

        RectTransform Panel(RectTransform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, Color? color = null)
        {
            var go = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            Place(rt, anchor, pivot, pos, size);
            go.GetComponent<Image>().color = color ?? PanelColor;
            return rt;
        }

        Text Label(RectTransform parent, int size, TextAnchor align, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var t = go.GetComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        Button supplyButton;
        Text supplyLabel;

        Button MakeButton(string name, out Text label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(buttonRow, false);
            go.GetComponent<Image>().color = new Color(0.16f, 0.19f, 0.24f, 1f);
            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1.3f, 1.3f, 1.3f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.7f);
            button.colors = colors;
            label = Label((RectTransform)go.transform, 14, TextAnchor.MiddleCenter, TextColor);
            label.supportRichText = true;
            label.lineSpacing = 0.9f;
            return button;
        }

        void RebuildButtons(Building building, UnitData builder)
        {
            foreach (var tb in trainButtons) Destroy(tb.button.gameObject);
            trainButtons.Clear();
            foreach (var bb in buildButtons) Destroy(bb.button.gameObject);
            buildButtons.Clear();
            if (supplyButton) Destroy(supplyButton.gameObject);
            supplyButton = null;
            tooltip.gameObject.SetActive(false);
            shownBuilding = building;
            shownConstructed = building && building.IsConstructed;
            shownBuilder = builder;

            if (!building && builder && builder.buildable != null)
            {
                foreach (var type in builder.buildable)
                {
                    if (!type) continue;
                    var button = MakeButton(type.displayName, out var label);
                    var captured = type;
                    button.onClick.AddListener(() => StartBuild(captured));
                    var trigger = button.gameObject.AddComponent<EventTrigger>();
                    AddTrigger(trigger, EventTriggerType.PointerEnter, () => ShowBuildTooltip(captured));
                    AddTrigger(trigger, EventTriggerType.PointerExit, () => tooltip.gameObject.SetActive(false));
                    buildButtons.Add((button, type, label));
                }
                return;
            }
            if (!building || !building.IsConstructed) return;

            if (building.Data.maxSupplyUpgrades > 0)
            {
                supplyButton = MakeButton("Expand Supply", out supplyLabel);
                supplyButton.onClick.AddListener(UpgradeSupply);
                var trig = supplyButton.gameObject.AddComponent<EventTrigger>();
                AddTrigger(trig, EventTriggerType.PointerEnter, () =>
                {
                    var d = shownBuilding ? shownBuilding.Data : null;
                    if (!d) return;
                    tooltipText.text = $"<b><size=22>Expand Supply</size></b>   <color=#9AA3AE>[Z]</color>\n" +
                                       $"<color=#B8BEC6>Adds {d.supplyUpgradeAmount} supply to this {d.displayName}.</color>\n" +
                                       $"<color=#73E6FF>{d.supplyUpgradeCost} crystal</color>   {d.supplyUpgradeTime:0}s   " +
                                       $"({shownBuilding.SupplyUpgradesDone}/{d.maxSupplyUpgrades} done)";
                    tooltip.gameObject.SetActive(true);
                });
                AddTrigger(trig, EventTriggerType.PointerExit, () => tooltip.gameObject.SetActive(false));
            }
            if (building.Data.trainable == null) return;

            foreach (var unit in building.Data.trainable)
            {
                if (!unit) continue;
                var button = MakeButton(unit.displayName, out var label);
                var go = button.gameObject;
                var captured = unit;
                button.onClick.AddListener(() => Train(captured));
                var trigger = go.AddComponent<EventTrigger>();
                AddTrigger(trigger, EventTriggerType.PointerEnter, () => ShowTooltip(captured));
                AddTrigger(trigger, EventTriggerType.PointerExit, () => tooltip.gameObject.SetActive(false));
                trainButtons.Add((button, unit, label));
            }
        }

        static void AddTrigger(EventTrigger trigger, EventTriggerType type, System.Action action)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(_ => action());
            trigger.triggers.Add(entry);
        }

        void ShowTooltip(UnitData u)
        {
            sb.Clear();
            sb.Append($"<b><size=22>{u.displayName}</size></b>   <color=#9AA3AE>[{u.hotkey}]</color>\n");
            if (!string.IsNullOrEmpty(u.description)) sb.Append($"<color=#B8BEC6>{u.description}</color>\n");
            sb.Append($"<color=#73E6FF>{u.cost} crystal</color>   {u.supply} supply   {u.trainTime:0}s\n");
            sb.Append($"Health {u.maxHealth:0}   Armor {u.armor}   Speed {u.moveSpeed:0.#}\n");
            if (u.attackDamage > 0f)
                sb.Append($"Damage {u.attackDamage:0} every {u.attackCooldown:0.#}s   Range {(u.IsRanged ? u.attackRange.ToString("0") : "melee")}");
            if (u.attackStyle == AttackStyle.Shell && u.splashRadius > 0f) sb.Append("\nShells splash nearby enemies");
            else if (u.attackStyle == AttackStyle.Beam) sb.Append("\nSustained energy beam");
            if (u.canGather) sb.Append("\nGathers crystal");
            tooltipText.text = sb.ToString();
            tooltip.gameObject.SetActive(true);
        }

        void ShowBuildTooltip(BuildingData b)
        {
            sb.Clear();
            sb.Append($"<b><size=22>{b.displayName}</size></b>   <color=#9AA3AE>[{b.buildHotkey}]</color>\n");
            if (!string.IsNullOrEmpty(b.description)) sb.Append($"<color=#B8BEC6>{b.description}</color>\n");
            sb.Append($"<color=#73E6FF>{b.cost} crystal</color>   {b.buildTime:0}s to build   Health {b.maxHealth:0}\n");
            if (b.supplyProvided > 0) sb.Append($"Provides {b.supplyProvided} supply\n");
            if (b.trainable != null && b.trainable.Length > 0)
            {
                sb.Append("Trains ");
                for (int i = 0; i < b.trainable.Length; i++)
                    if (b.trainable[i]) sb.Append(i > 0 ? ", " : "").Append(b.trainable[i].displayName);
                sb.Append('\n');
            }
            if (b.requires && !Building.HasCompleted(GameManager.Instance.PlayerTeam, b.requires))
                sb.Append($"<color=#FF8C5A>Requires a finished {b.requires.displayName}</color>");
            tooltipText.text = sb.ToString();
            tooltip.gameObject.SetActive(true);
        }

        void StartBuild(BuildingData type)
        {
            if (!selection || GameManager.Instance.IsGameOver) return;
            var result = selection.BeginPlacement(type);
            if (result == PlaceResult.Ok) { SoundFX.Play(Sfx.Select, 0.5f); return; }
            SoundFX.Play(Sfx.Error, 0.7f);
            OnPlacementFailed(result);
        }

        void OnPlacementFailed(PlaceResult result)
        {
            switch (result)
            {
                case PlaceResult.NotEnoughCrystal: ShowMessage("Not enough crystal"); break;
                case PlaceResult.Locked:
                    var t = selection ? selection.PlacingType : null;
                    ShowMessage(t && t.requires ? $"Requires a finished {t.requires.displayName}" : "Not available yet"); break;
                case PlaceResult.OutOfBounds: ShowMessage("Can't build outside the map"); break;
                case PlaceResult.Blocked: ShowMessage("Can't build there"); break;
            }
        }

        void SetHelp(bool open)
        {
            helpOpen = open;
            helpText.text = open
                ? "Left-click / drag: select   Double-click: all of a type   Right-click: move, attack, gather, set rally\n" +
                  "A + click: attack-move   S: stop   Ctrl+1-9: save group   1-9: recall (twice to jump)\n" +
                  "F1: idle workers   Space: jump to last alert   Arrows / screen edge / right- or middle-drag: pan   Wheel: zoom\n" +
                  "Workers selected: D depot, B barracks, F foundry, C command hall, then click to place (Shift for more, Esc cancels)\n" +
                  "Building selected: Q W E train, Backspace cancels   M: mute   <color=#9AA3AE>H: hide help</color>"
                : "<color=#9AA3AE>H: controls</color>";
        }

        void OnEnable()
        {
            if (GameManager.Instance) Subscribe();
        }

        void Start() => Subscribe();

        bool subscribed;

        void Subscribe()
        {
            if (subscribed || !GameManager.Instance) return;
            subscribed = true;
            GameManager.Instance.CrystalsDeposited += OnDeposit;
            GameManager.Instance.PlayerAttacked += OnPlayerAttacked;
            if (selection) selection.PlacementFailed += OnPlacementFailed;
        }

        void OnDisable()
        {
            if (!subscribed || !GameManager.Instance) return;
            subscribed = false;
            GameManager.Instance.CrystalsDeposited -= OnDeposit;
            GameManager.Instance.PlayerAttacked -= OnPlayerAttacked;
            if (selection) selection.PlacementFailed -= OnPlacementFailed;
        }

        void OnDeposit(int team, int amount, Vector3 where)
        {
            if (team != GameManager.Instance.PlayerTeam) return;
            floaters.Add((where + Vector3.up * 2f, $"+{amount}", CrystalColor, 0f));
            SoundFX.PlayAt(Sfx.Deposit, where, 0.6f);
        }

        void OnPlayerAttacked(Vector3 where)
        {
            var cam = Camera.main;
            var vp = cam ? cam.WorldToViewportPoint(where) : Vector3.zero;
            bool onScreen = vp.z > 0f && vp.x > 0f && vp.x < 1f && vp.y > 0f && vp.y < 1f;
            if (onScreen) return; // the player can already see the fight
            ShowMessage("You are under attack!  (Space to look)", 4f);
            SoundFX.Play(Sfx.Alert, 0.8f);
        }

        // ---------- Runtime ----------

        void Update()
        {
            var gm = GameManager.Instance;
            if (!gm) return;
            int team = gm.PlayerTeam;
            UpdateMenus();

            int used = gm.SupplyUsed(team), cap = gm.SupplyCap(team);
            string supplyColor = used >= cap ? "#FF8C5A" : "#E8EAEE";
            resourceText.text = $"<color=#73E6FF>Crystal</color>  {gm.Crystals(team)}        Supply  <color={supplyColor}>{used} / {cap}</color>";

            var building = selection ? selection.PrimaryOwnBuilding : null;
            var builder = building ? null : SelectedBuilder(gm);
            if (building != shownBuilding || builder != shownBuilder || (building && building.IsConstructed != shownConstructed))
                RebuildButtons(building, builder);
            UpdateSelectionPanel(gm, building);
            UpdateButtons(gm, building);
            UpdateBuildButtons(gm);
            if (!gm.Paused)
            {
                HandleTrainHotkeys(building);
                HandleBuildHotkeys();
            }

            int secs = Mathf.FloorToInt(gm.MatchTime);
            clockText.text = $"{secs / 60:00}:{secs % 60:00}";

            int idle = selection ? selection.IdleWorkerCount : 0;
            idleButton.SetActive(idle > 0 && !gm.IsGameOver);
            if (idle > 0) idleText.text = $"Idle workers: {idle}  (F1)";

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.hKey.wasPressedThisFrame) { SetHelp(!helpOpen); helpAutoHide = -1f; }
                if (kb.mKey.wasPressedThisFrame)
                {
                    SoundFX.Muted = !SoundFX.Muted;
                    ShowMessage(SoundFX.Muted ? "Sound off" : "Sound on", 1.2f);
                }
            }
            if (helpAutoHide > 0f && gm.MatchTime > helpAutoHide) { SetHelp(false); helpAutoHide = -1f; }
            if (!building && !builder && tooltip.gameObject.activeSelf) tooltip.gameObject.SetActive(false);

            modeText.text = selection && selection.Placing
                ? $"Place {selection.PlacingType.displayName}: left-click to build (Shift for more), right-click or Esc to cancel"
                : selection && selection.AttackMode ? "Attack-move: left-click a point or an enemy (right-click to cancel)" : "";
            if (messageTimer > 0f)
            {
                messageTimer -= Time.unscaledDeltaTime;
                if (messageTimer <= 0f) messageText.text = "";
            }

            if (gm.IsGameOver && !bannerText.gameObject.activeSelf)
            {
                bool won = gm.Winner == team;
                bannerText.text = (won ? "<color=#7CF29A>VICTORY</color>" : "<color=#FF6B5A>DEFEAT</color>") +
                                  "\n<size=30>Press R to play again</size>";
                bannerText.gameObject.SetActive(true);
                var mine = gm.Stats(team);
                var theirs = gm.Stats(team == 0 ? 1 : 0);
                int secs2 = Mathf.FloorToInt(gm.MatchTime);
                statsText.text = $"Match time {secs2 / 60}:{secs2 % 60:00}   ·   Difficulty {MatchSettings.Difficulty}\n" +
                                 $"Crystal mined  <color=#73E6FF>{mine.gathered}</color>   ·   Units trained  {mine.trained}\n" +
                                 $"Enemy units destroyed  {theirs.unitsLost}   ·   Enemy buildings destroyed  {theirs.buildingsLost}\n" +
                                 $"Units lost  {mine.unitsLost}   ·   Buildings lost  {mine.buildingsLost}";
                statsText.gameObject.SetActive(true);
                endDim.gameObject.SetActive(true);
            }
        }

        void UpdateSelectionPanel(GameManager gm, Building building)
        {
            var sel = selection ? selection.Selected : null;
            queueBar.transform.parent.gameObject.SetActive(false);
            queueText.text = "";

            if (sel == null || sel.Count == 0)
            {
                titleText.text = "Nothing selected";
                detailText.text = "Drag a box around your workers, then right-click a crystal deposit to gather.";
                return;
            }

            if (sel.Count == 1)
            {
                var e = sel[0];
                titleText.text = e.DisplayName + (e.Team != gm.PlayerTeam ? $"  <size=20>({gm.Config.TeamName(e.Team)})</size>" : "");
                titleText.supportRichText = true;
                sb.Clear();
                sb.Append($"Health {Mathf.CeilToInt(e.Health)} / {Mathf.CeilToInt(e.MaxHealth)}    Armor {e.Armor}\n");
                if (e is Unit u)
                {
                    if (u.CanAttack) sb.Append($"Damage {u.Data.attackDamage:0}    Range {(u.Data.IsRanged ? u.Data.attackRange.ToString("0") : "melee")}\n");
                    sb.Append(DescribeOrder(u));
                }
                else if (e is Building site && !site.IsConstructed)
                {
                    sb.Append(site.Team == gm.PlayerTeam ? "Under construction. Backspace cancels (75% refund)." : "Under construction.");
                }
                else if (e is Building b)
                {
                    sb.Append($"Provides {b.SupplyProvided} supply");
                    if (b.Data.isDropOff) sb.Append("    Accepts crystal");
                    sb.Append('\n');
                    if (b.Team == gm.PlayerTeam) sb.Append(b.HasRally ? "Right-click to move the rally point" : "Right-click to set a rally point");
                }
                detailText.text = sb.ToString();
            }
            else
            {
                titleText.text = $"{sel.Count} selected";
                var counts = new Dictionary<string, int>();
                foreach (var e in sel) counts[e.DisplayName] = counts.TryGetValue(e.DisplayName, out var c) ? c + 1 : 1;
                sb.Clear();
                foreach (var kv in counts) sb.Append($"{kv.Value} x {kv.Key}\n");
                detailText.text = sb.ToString();
            }

            if (building && !building.IsConstructed)
            {
                queueText.text = $"Constructing   {building.BuildProgress01 * 100f:0}%";
                queueBar.transform.parent.gameObject.SetActive(true);
                queueBar.rectTransform.anchorMax = new Vector2(building.BuildProgress01, 1f);
            }
            else if (building && building.Queue.Count > 0)
            {
                queueText.text = $"Training {building.Queue[0].displayName}" +
                                 (building.Queue.Count > 1 ? $"   (+{building.Queue.Count - 1} queued)" : "");
                queueBar.transform.parent.gameObject.SetActive(true);
                queueBar.rectTransform.anchorMax = new Vector2(building.Progress01, 1f);
            }
        }

        static string DescribeOrder(Unit u)
        {
            string cargo = u.Carried > 0 ? $"    Carrying {u.Carried} crystal" : "";
            return u.Order switch
            {
                UnitOrder.Move => "Moving",
                UnitOrder.AttackMove => "Attack-moving",
                UnitOrder.Attack => u.Target ? $"Attacking {u.Target.DisplayName}" : "Attacking",
                UnitOrder.Build => u.BuildSite ? $"Building {u.BuildSite.DisplayName}" : "Building",
                UnitOrder.Gather => (u.IsHarvesting ? "Harvesting" : "Gathering") + cargo,
                _ => (u.Target ? $"Fighting {u.Target.DisplayName}" : "Idle") + cargo,
            };
        }

        void UpdateButtons(GameManager gm, Building building)
        {
            if (!building) return;
            int team = gm.PlayerTeam;
            bool full = building.Queue.Count >= building.Data.maxQueue;
            foreach (var (button, unit, label) in trainButtons)
            {
                bool affordable = gm.Crystals(team) >= unit.cost;
                bool supply = gm.SupplyUsed(team) + unit.supply <= gm.SupplyCap(team);
                button.interactable = affordable && supply && !full && !gm.IsGameOver;
                string costColor = affordable ? "#73E6FF" : "#FF8C5A";
                label.text = $"<b>{unit.displayName}</b>\n<color={costColor}>{unit.cost}</color>  <color=#9AA3AE>[{unit.hotkey}]</color>";
            }
            // Keep the expansion button last in the grid.
            if (supplyButton)
            {
                supplyButton.transform.SetAsLastSibling();
                var d = building.Data;
                bool affordable = gm.Crystals(team) >= d.supplyUpgradeCost;
                supplyButton.interactable = building.CanUpgradeSupply && affordable && !gm.IsGameOver;
                string costColor = affordable ? "#73E6FF" : "#FF8C5A";
                supplyLabel.text = building.IsUpgradingSupply
                    ? $"<b>Expanding</b>\n{building.UpgradeProgress01 * 100f:0}%"
                    : building.SupplyUpgradesDone >= d.maxSupplyUpgrades
                        ? "<b>Supply</b>\n<color=#9AA3AE>maxed</color>"
                        : $"<b>+{d.supplyUpgradeAmount} Supply</b>\n<color={costColor}>{d.supplyUpgradeCost}</color>  <color=#9AA3AE>[Z]</color>";
            }
        }

        Unit SelectedBuilderUnit(GameManager gm)
        {
            if (!selection) return null;
            foreach (var e in selection.Selected)
                if (e is Unit u && u.Team == gm.PlayerTeam && u.IsAlive && u.Data.buildable != null && u.Data.buildable.Length > 0)
                    return u;
            return null;
        }

        UnitData SelectedBuilder(GameManager gm)
        {
            var u = SelectedBuilderUnit(gm);
            return u ? u.Data : null;
        }

        void UpdateBuildButtons(GameManager gm)
        {
            int team = gm.PlayerTeam;
            foreach (var (button, type, label) in buildButtons)
            {
                bool unlocked = !type.requires || Building.HasCompleted(team, type.requires);
                bool affordable = gm.Crystals(team) >= type.cost;
                bool active = selection && selection.PlacingType == type;
                button.interactable = unlocked && affordable && !gm.IsGameOver;
                button.GetComponent<Image>().color = active ? new Color(0.22f, 0.36f, 0.28f, 1f) : new Color(0.16f, 0.19f, 0.24f, 1f);
                string costColor = affordable ? "#73E6FF" : "#FF8C5A";
                label.text = unlocked
                    ? $"<b>{type.displayName}</b>\n<color={costColor}>{type.cost}</color>  <color=#9AA3AE>[{type.buildHotkey}]</color>"
                    : $"<b>{type.displayName}</b>\n<color=#9AA3AE>needs {type.requires.displayName}</color>";
            }
        }

        void HandleBuildHotkeys()
        {
            var kb = Keyboard.current;
            if (kb == null || buildButtons.Count == 0) return;
            foreach (var (_, type, _) in buildButtons)
                if (type.buildHotkey != Key.None && kb[type.buildHotkey].wasPressedThisFrame) StartBuild(type);
        }

        void UpgradeSupply()
        {
            if (!shownBuilding) return;
            var result = shownBuilding.TryUpgradeSupply();
            SoundFX.Play(result == TrainResult.Ok ? Sfx.Command : Sfx.Error, 0.7f);
            if (result == TrainResult.NotEnoughCrystal) ShowMessage("Not enough crystal");
            else if (result != TrainResult.Ok) ShowMessage(shownBuilding.IsUpgradingSupply ? "Already expanding supply" : "Supply is maxed out");
        }

        void HandleTrainHotkeys(Building building)
        {
            var kb = Keyboard.current;
            if (!building || kb == null) return;
            if (!building.IsConstructed)
            {
                if (kb.backspaceKey.wasPressedThisFrame) { building.CancelConstruction(); SoundFX.Play(Sfx.Command, 0.7f); }
                return;
            }
            if (kb.backspaceKey.wasPressedThisFrame) building.CancelLast();
            if (supplyButton && kb.zKey.wasPressedThisFrame) UpgradeSupply();
            foreach (var (_, unit, _) in trainButtons)
                if (unit.hotkey != Key.None && kb[unit.hotkey].wasPressedThisFrame) Train(unit);
        }

        void Train(UnitData unit)
        {
            if (!shownBuilding) return;
            var result = shownBuilding.TryQueue(unit);
            SoundFX.Play(result == TrainResult.Ok ? Sfx.Command : Sfx.Error, 0.7f);
            switch (result)
            {
                case TrainResult.NotEnoughCrystal: ShowMessage("Not enough crystal"); break;
                case TrainResult.NotEnoughSupply: ShowMessage("Not enough supply: build a Supply Depot"); break;
                case TrainResult.QueueFull: ShowMessage("Training queue is full"); break;
            }
        }

        public void ShowMessage(string text, float seconds = 2f)
        {
            messageText.text = text;
            messageTimer = seconds;
        }

        // Health bars for selected or damaged things.
        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            var cam = Camera.main;
            if (!cam) return;
            float uiScale = Screen.height / 1080f;
            var tex = Texture2D.whiteTexture;

            foreach (var e in Entity.All)
            {
                if (!e.IsAlive || e.HiddenByFog) continue;
                bool sel = selection && selection.IsSelected(e);
                if (!sel && e.Health >= e.MaxHealth) continue;
                var sp = cam.WorldToScreenPoint(e.transform.position + Vector3.up * e.BarHeight);
                if (sp.z < 0f) continue;

                float w = Mathf.Clamp(e.Radius * 34f, 34f, 130f) * uiScale, h = 6f * uiScale;
                var r = new Rect(sp.x - w * 0.5f, Screen.height - sp.y - h, w, h);
                float k = Mathf.Clamp01(e.Health / e.MaxHealth);
                GUI.color = new Color(0f, 0f, 0f, 0.75f);
                GUI.DrawTexture(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), tex);
                GUI.color = k > 0.6f ? new Color(0.35f, 0.9f, 0.4f) : k > 0.3f ? new Color(1f, 0.8f, 0.25f) : new Color(1f, 0.3f, 0.25f);
                GUI.DrawTexture(new Rect(r.x, r.y, r.width * k, r.height), tex);
                if (e is Building b && !b.IsConstructed)
                {
                    var pr = new Rect(r.x, r.y + h + 3f * uiScale, r.width, h * 0.7f);
                    GUI.color = new Color(0f, 0f, 0f, 0.75f);
                    GUI.DrawTexture(new Rect(pr.x - 1, pr.y - 1, pr.width + 2, pr.height + 2), tex);
                    GUI.color = CrystalColor;
                    GUI.DrawTexture(new Rect(pr.x, pr.y, pr.width * b.BuildProgress01, pr.height), tex);
                }
            }
            GUI.color = Color.white;
            DrawFloaters(cam, uiScale);
        }

        GUIStyle floaterStyle;

        void DrawFloaters(Camera cam, float uiScale)
        {
            if (floaters.Count == 0) return;
            floaterStyle ??= new GUIStyle(GUI.skin.label) { font = font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            floaterStyle.fontSize = Mathf.RoundToInt(22 * uiScale);
            for (int i = floaters.Count - 1; i >= 0; i--)
            {
                var (pos, text, color, age) = floaters[i];
                age += Time.unscaledDeltaTime;
                if (age > 1.1f) { floaters.RemoveAt(i); continue; }
                floaters[i] = (pos, text, color, age);
                var sp = cam.WorldToScreenPoint(pos + Vector3.up * age * 1.2f);
                if (sp.z < 0f) continue;
                var r = new Rect(sp.x - 40, Screen.height - sp.y - 15, 80, 30);
                var shadow = new Color(0f, 0f, 0f, 0.7f * (1.1f - age));
                color.a = Mathf.Clamp01(1.4f - age);
                floaterStyle.normal.textColor = shadow;
                GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, floaterStyle);
                floaterStyle.normal.textColor = color;
                GUI.Label(r, text, floaterStyle);
            }
        }
    }
}
