using Godot;
using Xgame.Application.Characters;
using Xgame.Domain.Content;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace CheatMenu;

/// <summary>
/// The menu window, built from plain Godot controls (no custom node classes, so nothing needs registering with the engine).
/// Fonts go through the game's own UiType.Apply so Chinese names render with the game's fonts.
/// </summary>
internal sealed class MenuUi : IDisposable
{
    private const int MaxResults = 150;

    private readonly GameBootstrap _g;
    private readonly CanvasLayer _layer = new() { Layer = 100, Visible = false };

    private Label _status;
    private Label _stones, _karma;
    private Label _craftGrade, _craftAptitude;
    private LineEdit _craftGradeInput, _craftAptitudeInput;
    private OptionButton _craftPicker;
    private CraftModelDefinition _craftModel;
    private string[] _craftIds = Array.Empty<string>();
    private readonly Dictionary<string, Label> _trackLabels = new();
    private readonly Dictionary<string, LineEdit> _trackInputs = new();

    private LineEdit _itemCount, _realmSearch, _stoneInput;
    private ItemList _itemList, _artList, _realmList;
    private List<DebugConsoleEntry> _realmHits = new();

    // items browser
    private OptionButton _catBox, _tierBox;
    private LineEdit _itemFilter;
    private List<ItemDefinition> _itemRows = new();
    private bool _itemsReady;

    // stats / growth
    private readonly Dictionary<string, Label> _statLabels = new();
    private readonly Dictionary<string, LineEdit> _statInputs = new();
    private readonly Dictionary<string, Label> _pctLabels = new();
    private readonly Dictionary<string, LineEdit> _pctInputs = new();
    private Label _hookLabel, _bonusState;

    // techniques browser, breakthrough, vitals
    private OptionButton _artClassBox, _artModeBox;
    private LineEdit _artFilter, _vitInput, _focInput;
    private List<Edits.BookStatus> _books = new();
    private List<Edits.BookStatus> _bookRows = new();
    private Label _btLabel, _vitLabel;
    private bool _booksReady;

    // life / teleport
    private Label _lifeLabel, _whereLabel;
    private LineEdit _ageInput, _lifeInput, _placeFilter;
    private ItemList _placeList;
    private List<(string id, string name, string county, string type)> _placeRows = new();

    // sect / favor
    private Label _sectLabel, _favorLabel;
    private LineEdit _sectInput, _favorSearch, _favorInput;
    private ItemList _favorList;
    private List<(string id, string name, int value)> _favorHits = new();

    public bool Visible => GodotObject.IsInstanceValid(_layer) && _layer.Visible;
    public bool IsAlive => GodotObject.IsInstanceValid(_layer) && _layer.IsInsideTree();

    public MenuUi(GameBootstrap host)
    {
        _g = host;
        Build();
        host.AddChild(_layer);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_layer)) _layer.QueueFree();
    }

    public void SetVisible(bool visible)
    {
        _layer.Visible = visible;
        if (visible)
        {
            RefreshLive();
            PrefillInputs();
        }
    }

    // ================================================================= building blocks

    private static T Style<T>(T control, UiType.Tier tier = UiType.Tier.Body) where T : Control
    {
        try { return UiType.Apply(control, tier); }
        catch { return control; } // a styling hiccup must never stop the menu from opening
    }

    private static Label MakeLabel(string text, UiType.Tier tier = UiType.Tier.Body, bool wrap = false, float width = 0)
    {
        var l = Style(new Label { Text = text }, tier);
        if (wrap)
        {
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.CustomMinimumSize = new Vector2(width > 0 ? width : 780, 0);
        }
        return l;
    }

    private Button MakeButton(string text, Action onPress)
    {
        var b = Style(new Button { Text = text });
        b.Pressed += () => Safe(onPress);
        return b;
    }

    private static LineEdit MakeEdit(string placeholder, string text = "", float width = 160)
    {
        return Style(new LineEdit { PlaceholderText = placeholder, Text = text, CustomMinimumSize = new Vector2(width, 0) });
    }

    private static HBoxContainer Row(params Control[] children)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        foreach (var c in children) row.AddChild(c);
        return row;
    }

    private static VBoxContainer Page(string title)
    {
        var page = new VBoxContainer { Name = title, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        page.AddThemeConstantOverride("separation", 10);
        return page;
    }

    private void Safe(Action action)
    {
        try { action(); }
        catch (Exception e)
        {
            GD.PrintErr("[CheatMenu] " + e);
            SetStatus(e.Message, false);
        }
        RefreshLive();
    }

    private void SetStatus(string text, bool ok)
    {
        if (_status == null) return;
        _status.Text = text;
        _status.AddThemeColorOverride("font_color", ok ? new Color(0.55f, 0.9f, 0.55f) : new Color(1f, 0.55f, 0.5f));
    }

    // ================================================================= layout

    private void Build()
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(860, 620), MouseFilter = Control.MouseFilterEnum.Stop };
        panel.SetAnchorsPreset(Control.LayoutPreset.Center);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Both;

        var margin = new MarginContainer();
        foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
            margin.AddThemeConstantOverride(side, 14);
        panel.AddChild(margin);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 8);
        margin.AddChild(root);

        var title = MakeLabel($"Cheat Menu   ({CheatMenuMod.Hotkey} to close)", UiType.Tier.Title);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        root.AddChild(Row(title, MakeButton("Close", () => SetVisible(false))));

        var problems = GameApi.Problems();
        if (problems.Count > 0)
        {
            var warn = MakeLabel("This game version no longer matches the mod. Missing: " + string.Join(", ", problems) +
                                 ". Update the mod for the new version; the menu is disabled.", wrap: true);
            warn.AddThemeColorOverride("font_color", new Color(1f, 0.55f, 0.5f));
            root.AddChild(warn);
        }
        else
        {
            var tabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            Style(tabs);
            tabs.AddChild(BuildResourcesTab());
            tabs.AddChild(BuildCultivationTab());
            tabs.AddChild(BuildStatsTab());
            tabs.AddChild(BuildItemsTab());
            tabs.AddChild(BuildTechniquesTab());
            tabs.AddChild(BuildLifeTab());
            tabs.AddChild(BuildTeleportTab());
            tabs.AddChild(BuildSectTab());
            tabs.AddChild(BuildFavorTab());
            tabs.AddChild(BuildKarmaTab());
            tabs.AddChild(BuildCraftsTab());
            root.AddChild(tabs);
        }

        _status = MakeLabel("Ready. Do not use while a battle, loading screen or time-skip is running.", UiType.Tier.Caption, wrap: true);
        root.AddChild(_status);

        _layer.AddChild(panel);
    }

    private Control BuildCraftsTab()
    {
        var page = Page("Crafts");
        _craftPicker = Style(new OptionButton());
        _craftPicker.ItemSelected += _ =>
        {
            _craftGradeInput.Clear();
            _craftAptitudeInput.Clear();
            RefreshLive();
        };
        page.AddChild(Row(MakeLabel("Craft"), _craftPicker));

        _craftGrade = MakeLabel("Grade: -");
        _craftAptitude = MakeLabel("Aptitude: -");
        _craftGradeInput = MakeEdit("Grade");
        _craftAptitudeInput = MakeEdit("Aptitude");
        page.AddChild(Row(_craftGrade, _craftGradeInput, MakeButton("Set grade", () =>
        {
            int grade = GameApi.SetCraftGrade(_g, SelectedCraftId(), ReadNumber(_craftGradeInput));
            _craftGradeInput.Text = grade.ToString();
            SetStatus($"Craft grade set to {grade}.", true);
        })));
        page.AddChild(Row(_craftAptitude, _craftAptitudeInput, MakeButton("Set aptitude", () =>
        {
            int aptitude = GameApi.SetCraftAptitude(_g, SelectedCraftId(), ReadNumber(_craftAptitudeInput));
            _craftAptitudeInput.Text = aptitude.ToString();
            SetStatus($"Craft aptitude set to {aptitude}.", true);
        })));
        page.AddChild(MakeLabel("Changing grade resets practice for the selected craft. Higher grades may unlock recipes and items early.",
            UiType.Tier.Caption, wrap: true));
        return page;
    }

    private string SelectedCraftId()
    {
        int selected = _craftPicker.Selected;
        if (selected < 0 || selected >= _craftIds.Length)
            throw new InvalidOperationException("Load a save and choose a craft first.");
        return _craftIds[selected];
    }

    private void RefreshCrafts(Xgame.Domain.World.WorldCharacter player, CraftModelDefinition model)
    {
        if (!ReferenceEquals(_craftModel, model))
        {
            _craftModel = model;
            _craftIds = model?.PlayerCrafts.Select(craft => craft.Id).ToArray() ?? Array.Empty<string>();
            _craftPicker.Clear();
            foreach (string id in _craftIds)
                _craftPicker.AddItem(UiText.T(id, ""));
            _craftPicker.Disabled = _craftIds.Length == 0;
            if (_craftIds.Length > 0) _craftPicker.Select(0);
            _craftGradeInput.Clear();
            _craftAptitudeInput.Clear();
        }

        if (player == null || _craftPicker.Selected < 0)
        {
            _craftGrade.Text = "Grade: -";
            _craftAptitude.Text = "Aptitude: -";
            return;
        }

        string craftId = SelectedCraftId();
        _craftGrade.Text = $"Grade: {player.Crafts?.TierOf(craftId) ?? 0} / {model.MaxTier}";
        _craftAptitude.Text = $"Aptitude: {CraftAptitudeRules.Of(player, craftId)} / {CraftAptitudeRules.Max}";
    }

    private Control BuildKarmaTab()
    {
        var page = Page("Karma");
        _karma = MakeLabel("Current karma: -");
        page.AddChild(_karma);

        const string clear = "Clear Karma, Keep Kill Records";
        const string clearKills = "Clear Kill Karma";
        page.AddChild(Row(
            KarmaAction(clear, "Clears ordinary Karma and credits any remaining kill Karma to bring the total to 0. Kill entries stay visible.", GameApi.ClearKarma),
            KarmaAction(clearKills, "Removes kill entries and the mod’s credit. Other Karma and life history stay intact.", GameApi.ClearKillKarma)));
        return page;
    }

    private Control KarmaAction(string title, string explanation, Func<GameBootstrap, int> apply)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var dialog = new ConfirmationDialog { Title = title, DialogText = explanation };
        column.AddChild(dialog);
        dialog.Confirmed += () => Safe(() => SetStatus($"{title} applied. Karma is now {apply(_g):N0}.", true));
        column.AddChild(MakeButton(title, () =>
        {
            if (GameApi.Player(_g) == null) throw new InvalidOperationException("Load or start a save first.");
            dialog.PopupCentered();
        }));
        column.AddChild(MakeLabel(explanation, UiType.Tier.Caption, wrap: true, width: 340));
        return column;
    }

    private Control BuildResourcesTab()
    {
        var page = Page("Resources");

        _stones = MakeLabel("Spirit stones: -");
        page.AddChild(_stones);

        _stoneInput = MakeEdit("amount", "0");
        page.AddChild(Row(
            MakeLabel("Amount:"), _stoneInput,
            MakeButton("Set exactly", () => { var v = ReadNumber(_stoneInput); GameApi.SetStones(_g, v); SetStatus($"Spirit stones set to {Math.Clamp(v, 0, GameApi.StoneCap):N0}.", true); }),
            MakeButton("Add", () => { var v = ReadNumber(_stoneInput); GameApi.AddStones(_g, v); SetStatus($"Added {v:N0} spirit stones.", true); })));

        page.AddChild(Row(
            MakeButton("+1,000", () => QuickStones(1_000)),
            MakeButton("+100,000", () => QuickStones(100_000)),
            MakeButton("+10,000,000", () => QuickStones(10_000_000)),
            MakeButton("Reset to 0", () => { GameApi.SetStones(_g, 0); SetStatus("Spirit stones set to 0.", true); })));

        page.AddChild(MakeLabel($"Stones are capped at {GameApi.StoneCap:N0}.", UiType.Tier.Caption));
        page.AddChild(new HSeparator());
        page.AddChild(Row(MakeButton("Refill HP and focus", () => { GameApi.Refill(_g); SetStatus("HP and focus refilled.", true); })));
        page.AddChild(new HSeparator());
        page.AddChild(Row(MakeButton("Back up saves", () =>
        {
            var where = GameApi.BackupSaves(_g);
            SetStatus("Saves copied to: " + where, true);
        }), MakeLabel("Copies your save folder to a timestamped folder (cheatmenu_backups) next to it. It only copies; nothing is changed.", UiType.Tier.Caption, wrap: true, width: 560)));
        return page;
    }

    private void QuickStones(long amount)
    {
        GameApi.AddStones(_g, amount);
        SetStatus($"Added {amount:N0} spirit stones.", true);
    }

    private Control BuildCultivationTab()
    {
        var page = Page("Cultivation");
        page.AddChild(MakeLabel(
            "Type the exact value for a track and press Set. The right-hand number is the game's requirement, so you can " +
            "set e.g. 254 of 556. Values are clamped to 0..requirement. Fill the bar, then break through in the normal game way.",
            UiType.Tier.Caption, wrap: true));

        AddTrackBlock(page, GameApi.Main);
        AddTrackBlock(page, GameApi.Body);
        AddTrackBlock(page, GameApi.Spirit);

        page.AddChild(Row(MakeButton("Fill every bar", () =>
        {
            int filled = 0;
            var p = GameApi.Player(_g) ?? throw new InvalidOperationException("No game in progress.");
            foreach (var track in new[] { GameApi.Main, GameApi.Body, GameApi.Spirit })
            {
                if (track != GameApi.Main && !GameApi.HasBar(p, track)) continue;
                if (GameApi.FillPoints(_g, track)) filled++;
            }
            SetStatus($"Filled {filled} bar(s).", true);
        })));

        page.AddChild(new HSeparator());
        _btLabel = MakeLabel("", wrap: true);
        page.AddChild(Row(MakeButton("Guaranteed breakthrough: on / off", () =>
        {
            BreakthroughCheat.Enabled = !BreakthroughCheat.Enabled;
            if (BreakthroughCheat.Enabled) GameApi.MarkUsedNow(_g);
            RefreshBreakthroughLabel();
        }), _btLabel));
        page.AddChild(MakeLabel("While on, your breakthrough success roll always passes (the game normally caps it at 95%). Requirements such as a full bar, experience, elements or injuries still apply, and the tribulation fight itself is not skipped. Off every time the game starts.", UiType.Tier.Caption, wrap: true));

        page.AddChild(new HSeparator());
        page.AddChild(MakeLabel("Set realm  (like the built-in console: goes to stage 1 of that realm, points reset to 0, HP and focus refilled):",
            wrap: true));

        _realmSearch = MakeEdit("realm id or name (empty = all)", "", 260);
        _realmSearch.TextSubmitted += _ => Safe(SearchRealms);
        _realmList = NewList(150);
        page.AddChild(Row(_realmSearch, MakeButton("Search", () => Safe(SearchRealms)),
            MakeButton("Set realm", () => Safe(() => ApplySelected(_realmList, _realmHits, GameApi.ChangeRealm)))));
        page.AddChild(_realmList);
        return page;
    }

    private void AddTrackBlock(VBoxContainer page, string track)
    {
        var label = MakeLabel("-");
        _trackLabels[track] = label;
        var input = MakeEdit("points", "0", 120);
        _trackInputs[track] = input;

        page.AddChild(label);
        page.AddChild(Row(
            MakeLabel("Set to:"), input,
            MakeButton("Set", () =>
            {
                int applied = GameApi.SetPoints(_g, track, ReadNumber(input));
                SetStatus($"{TrackName(track)} points set to {applied:N0}.", true);
            }),
            MakeButton("Fill bar", () =>
            {
                SetStatus(GameApi.FillPoints(_g, track) ? $"{TrackName(track)} bar filled." : "That bar has no finite requirement.", true);
            }),
            MakeButton("Zero", () => { GameApi.SetPoints(_g, track, 0); SetStatus($"{TrackName(track)} points set to 0.", true); })));
    }

    private static string TrackName(string track) => track switch
    {
        GameApi.Body => "Body",
        GameApi.Spirit => "Spirit",
        _ => "Main cultivation",
    };

    private Control BuildItemsTab()
    {
        var page = Page("Items");
        _catBox = Style(new OptionButton { CustomMinimumSize = new Vector2(170, 0) });
        _tierBox = Style(new OptionButton { CustomMinimumSize = new Vector2(120, 0) });
        _catBox.ItemSelected += _ => Safe(RebuildItems);
        _tierBox.ItemSelected += _ => Safe(RebuildItems);
        _itemFilter = MakeEdit("filter by name or id", "", 220);
        _itemFilter.TextChanged += _ => Safe(RebuildItems);
        _itemCount = MakeEdit("count", "1", 70);
        _itemList = NewList(380);

        page.AddChild(Row(MakeLabel("Category:"), _catBox, MakeLabel("Tier:"), _tierBox, _itemFilter));
        page.AddChild(Row(MakeLabel("Count:"), _itemCount, MakeButton("Give selected", () => Safe(GiveSelectedItem))));
        page.AddChild(MakeLabel("All items are listed, sorted by tier then name. Uses the game's own give command, so a full bag is refused just like in the console.", UiType.Tier.Caption, wrap: true));
        page.AddChild(_itemList);
        return page;
    }

    private void EnsureItems()
    {
        if (_itemsReady) return;
        var c = GameApi.Content(_g);
        var all = c?.Items?.All;
        if (all == null || all.Count == 0) return;
        _catBox.Clear();
        _catBox.AddItem("All categories");
        foreach (var cat in all.Select(i => i.Category ?? "").Distinct().OrderBy(x => x)) _catBox.AddItem(cat);
        _tierBox.Clear();
        _tierBox.AddItem("All tiers");
        foreach (var t in all.Select(i => i.Tier).Distinct().OrderBy(x => x)) _tierBox.AddItem(t.ToString());
        _itemsReady = true;
        RebuildItems();
    }

    private void RebuildItems()
    {
        var all = GameApi.Content(_g)?.Items?.All;
        if (all == null || _catBox == null) return;
        string cat = _catBox.Selected > 0 ? _catBox.GetItemText(_catBox.Selected) : null;
        int tier = _tierBox.Selected > 0 && int.TryParse(_tierBox.GetItemText(_tierBox.Selected), out var t) ? t : int.MinValue;
        var q = (_itemFilter.Text ?? "").Trim();
        var hits = all.Where(i => (cat == null || (i.Category ?? "") == cat) && (tier == int.MinValue || i.Tier == tier));
        if (q.Length > 0)
            hits = hits.Where(i => (i.Id ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                   UiText.T(i.DisplayName ?? "", "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                   (i.DisplayName ?? "").Contains(q, StringComparison.OrdinalIgnoreCase));
        _itemRows = hits.OrderBy(i => i.Tier).ThenBy(i => i.Category).ThenBy(i => i.DisplayName).Take(1500).ToList();
        _itemList.Clear();
        foreach (var i in _itemRows)
            _itemList.AddItem($"T{i.Tier}   {UiText.T(i.DisplayName ?? i.Id, "")}    [{i.Category}{(string.IsNullOrEmpty(i.Subcategory) ? "" : "/" + i.Subcategory)}]    {i.Id}");
        SetStatus($"{_itemRows.Count} item(s){(_itemRows.Count == 1500 ? " (first 1500 - narrow the filter)" : "")}.", true);
    }

    private Control BuildTechniquesTab()
    {
        var page = Page("Techniques");
        _artClassBox = Style(new OptionButton { CustomMinimumSize = new Vector2(190, 0) });
        _artModeBox = Style(new OptionButton { CustomMinimumSize = new Vector2(200, 0) });
        _artModeBox.AddItem("Learnable right now");
        _artModeBox.AddItem("Everything");
        _artModeBox.AddItem("Already learned");
        _artClassBox.ItemSelected += _ => Safe(RebuildBooks);
        _artModeBox.ItemSelected += _ => Safe(RebuildBooks);
        _artFilter = MakeEdit("filter by name or id", "", 240);
        _artFilter.TextChanged += _ => Safe(RebuildBooks);
        _artList = NewList(400);

        page.AddChild(Row(MakeLabel("Show:"), _artModeBox, MakeLabel("Type:"), _artClassBox, _artFilter));
        page.AddChild(Row(MakeButton("Learn selected", () => Safe(LearnSelectedBook)),
            MakeButton("Refresh list", () => Safe(() => { _booksReady = false; EnsureBooks(); }))));
        page.AddChild(MakeLabel("\"Learnable right now\" uses the game's own rules on your current character. Learns at the highest layer your realm allows (same as the built-in console). Standalone arts cannot be pre-checked, so they only appear under Everything.", UiType.Tier.Caption, wrap: true));
        page.AddChild(_artList);
        return page;
    }

    private void EnsureBooks()
    {
        if (_booksReady || _artClassBox == null) return;
        var list = GameApi.Books(_g);
        if (list.Count == 0) return;
        _books = list;
        var keep = _artClassBox.Selected > 0 ? _artClassBox.GetItemText(_artClassBox.Selected) : null;
        _artClassBox.Clear();
        _artClassBox.AddItem("All types");
        foreach (var c in _books.Select(x => x.Class).Distinct().OrderBy(x => x)) _artClassBox.AddItem(c);
        if (keep != null) for (int i = 0; i < _artClassBox.ItemCount; i++) if (_artClassBox.GetItemText(i) == keep) _artClassBox.Select(i);
        _booksReady = true;
        RebuildBooks();
    }

    private void RebuildBooks()
    {
        if (_artList == null || !_booksReady) return;
        string cls = _artClassBox.Selected > 0 ? _artClassBox.GetItemText(_artClassBox.Selected) : null;
        int mode = _artModeBox.Selected;
        var q = (_artFilter.Text ?? "").Trim();
        _bookRows = _books.Where(b =>
                (cls == null || b.Class == cls) &&
                (mode == 1 || (mode == 0 && b.Learnable) || (mode == 2 && b.Known)) &&
                (q.Length == 0 || b.Id.Contains(q, StringComparison.OrdinalIgnoreCase) || b.Title.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(b => b.Class).ThenBy(b => b.Title).Take(1500).ToList();
        _artList.Clear();
        foreach (var b in _bookRows)
        {
            string state = b.Known ? $"learned (layer {b.Layer})" : b.Learnable ? $"learnable (up to layer {b.Layer})" : "cannot learn: " + b.Reason;
            _artList.AddItem($"{b.Title}    [{b.Class}]    {state}    {b.Id}");
        }
        SetStatus($"{_bookRows.Count} technique(s).", true);
    }

    private void LearnSelectedBook()
    {
        var sel = _artList.GetSelectedItems();
        if (sel.Length == 0 || sel[0] < 0 || sel[0] >= _bookRows.Count) throw new InvalidOperationException("Select a technique in the list first.");
        var b = _bookRows[sel[0]];
        var (ok, message) = GameApi.Learn(_g, b.Id);
        SetStatus(message, ok);
        if (ok) { _booksReady = false; EnsureBooks(); }
    }

    private void RefreshBreakthroughLabel()
    {
        if (_btLabel == null) return;
        _btLabel.Text = (BreakthroughCheat.Enabled ? "Guaranteed breakthrough: ON" : "Guaranteed breakthrough: off")
                        + (BreakthroughCheat.HookOk ? "" : "   (hook not installed: " + BreakthroughCheat.HookError + ")");
    }

    private static readonly (string key, string label, Func<CharacterAttributeView, double> read)[] SheetStats =
    {
        ("attack", "Might", v => v.Attack?.Value ?? 0),
        ("spell", "Dao", v => v.SpellPower?.Value ?? 0),
        ("bodydef", "Might Ward", v => v.BodyDefense?.Total ?? 0),
        ("spelldef", "Dao Ward", v => v.SpellDefense?.Total ?? 0),
        ("crit", "Crit", v => v.Crit?.Value ?? 0),
        ("critdamage", "Crit Damage", v => v.CritDamage?.Value ?? 0),
        ("lifesteal", "Lifesteal", v => v.Lifesteal?.Value ?? 0),
        ("statusresist", "Status Resist", v => v.StatusResist?.Total ?? 0),
        ("swiftness", "Swiftness", v => v.Swiftness?.Value ?? 0),
    };

    private static readonly (string stat, string label)[] PctStats =
    {
        (Xgame.Domain.World.CharacterModifiers.InsightPct, "Insight (study / cultivation efficiency)"),
        (Xgame.Domain.World.CharacterModifiers.VitalityCapPct, "Max HP"),
        (Xgame.Domain.World.CharacterModifiers.FocusCapPct, "Max focus (mana)"),
    };

    private Control BuildStatsTab()
    {
        var page = Page("Stats");
        var scroll = new ScrollContainer { Name = "Stats", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var inner = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        inner.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(inner);

        inner.AddChild(MakeLabel(
            "Add extra points on top of your normal stats. They show on the character sheet as \"debug\" and apply in battle. " +
            "Type the bonus you want (it replaces the previous bonus) and press Set. The number after \"sheet\" is your current total.",
            UiType.Tier.Caption, wrap: true));
        _hookLabel = MakeLabel("");
        inner.AddChild(_hookLabel);
        _bonusState = MakeLabel("");
        inner.AddChild(Row(_bonusState,
            MakeButton("Switch all stat bonuses on/off", () =>
            {
                DebugBonuses.Enabled = !DebugBonuses.Enabled;
                SetStatus(DebugBonuses.Enabled ? "Stat bonuses are ON." : "Stat bonuses are OFF (character is vanilla again).", true);
            }),
            MakeButton("Clear all stat bonuses", () => { DebugBonuses.ClearAll(); SetStatus("All stat bonuses removed.", true); })));
        inner.AddChild(new HSeparator());
        _vitLabel = MakeLabel("", wrap: true);
        _vitInput = MakeEdit("HP now", "0", 110);
        _focInput = MakeEdit("focus now", "0", 110);
        inner.AddChild(_vitLabel);
        inner.AddChild(Row(MakeLabel("HP:"), _vitInput,
            MakeButton("Set HP", () => { long v = ReadNumber(_vitInput); GameApi.SetVitals(_g, v, null); SetStatus($"HP set to {v} (limited to your maximum).", true); }),
            MakeLabel("Focus (mana):"), _focInput,
            MakeButton("Set focus", () => { long v = ReadNumber(_focInput); GameApi.SetVitals(_g, null, v); SetStatus($"Focus set to {v} (limited to your maximum).", true); })));
        inner.AddChild(Row(
            MakeButton("Fill HP and focus to max", () => { GameApi.SetVitalsToMax(_g); SetStatus("HP and focus filled.", true); }),
            MakeButton("Keep HP and focus full: on / off", () =>
            {
                GameApi.KeepFull = !GameApi.KeepFull;
                if (GameApi.KeepFull) GameApi.MarkUsedNow(_g);
                SetStatus(GameApi.KeepFull ? "Keep-full is ON (tops up about once a second)." : "Keep-full is off.", true);
            })));
        inner.AddChild(MakeLabel("Current values only; for a bigger maximum use the Max HP / Max focus percent boosts below. Keep-full is off at every game start; do not leave it on during loading screens.", UiType.Tier.Caption, wrap: true));
        inner.AddChild(new HSeparator());

        foreach (var (key, label, _) in SheetStats)
        {
            var info = MakeLabel(label, wrap: false);
            info.CustomMinimumSize = new Vector2(420, 0);
            _statLabels[key] = info;
            var input = MakeEdit("bonus", "0", 110);
            _statInputs[key] = input;
            var k = key; var l = label;
            inner.AddChild(Row(info, input,
                MakeButton("Set", () =>
                {
                    double v = ReadDouble(input);
                    DebugBonuses.Set(k, v);
                    if (v != 0) GameApi.MarkUsedNow(_g);
                    SetStatus($"{l} bonus set to {v:0.##}.", true);
                }),
                MakeButton("0", () => { DebugBonuses.Set(k, 0); input.Text = "0"; SetStatus($"{l} bonus removed.", true); })));
        }

        inner.AddChild(new HSeparator());
        inner.AddChild(MakeLabel(
            "Percent boosts (stored in the save as a modifier labelled \"Debug\"; they use the game's own formulas). " +
            "Insight multiplies study and cultivation gain, e.g. +200 means about three times the usual rate. 0 removes it.",
            UiType.Tier.Caption, wrap: true));
        foreach (var (stat, label) in PctStats)
        {
            var info = MakeLabel(label);
            info.CustomMinimumSize = new Vector2(420, 0);
            _pctLabels[stat] = info;
            var input = MakeEdit("percent", "0", 110);
            _pctInputs[stat] = input;
            var st = stat; var l = label;
            inner.AddChild(Row(info, input,
                MakeButton("Set %", () =>
                {
                    long v = ReadNumber(input);
                    GameApi.SetDebugPct(_g, st, v);
                    SetStatus($"{l}: debug bonus set to {Math.Clamp(v, -90, Edits.MaxDebugPct)}%.", true);
                }),
                MakeButton("0", () => { GameApi.SetDebugPct(_g, st, 0); input.Text = "0"; SetStatus($"{l}: debug bonus removed.", true); })));
        }
        page.AddChild(scroll);
        return page;
    }

    private Control BuildLifeTab()
    {
        var page = Page("Life");
        _lifeLabel = MakeLabel("-", wrap: true);
        _ageInput = MakeEdit("years", "0", 120);
        _lifeInput = MakeEdit("years", "0", 120);
        page.AddChild(_lifeLabel);
        page.AddChild(Row(MakeLabel("Current age:"), _ageInput,
            MakeButton("Set age", () => { long v = ReadNumber(_ageInput); GameApi.SetAge(_g, v); SetStatus($"Age set to {Math.Clamp(v, 0, Edits.MaxAge)}.", true); })));
        page.AddChild(Row(MakeLabel("Maximum lifespan:"), _lifeInput,
            MakeButton("Set lifespan", () =>
            {
                int got = GameApi.SetLifespan(_g, ReadNumber(_lifeInput));
                SetStatus($"Maximum lifespan is now {got} years.", true);
            })));
        page.AddChild(MakeLabel("Lifespan is worked out by the game from your realm plus bonus years; the menu adds or removes bonus years so the total matches what you type. Breaking through to a higher realm raises the base as usual.", UiType.Tier.Caption, wrap: true));
        return page;
    }

    private Control BuildTeleportTab()
    {
        var page = Page("Teleport");
        _whereLabel = MakeLabel("-");
        _placeFilter = MakeEdit("filter by name, county or id", "", 300);
        _placeFilter.TextChanged += _ => Safe(RebuildPlaces);
        _placeList = NewList(380);
        page.AddChild(_whereLabel);
        page.AddChild(Row(_placeFilter, MakeButton("Teleport to selected", () => Safe(TeleportSelected))));
        page.AddChild(MakeLabel("Instant, free, and no time passes. Do not use during a battle or while travelling. If the map looks stale, open and close it.", UiType.Tier.Caption, wrap: true));
        page.AddChild(_placeList);
        return page;
    }

    private void RebuildPlaces()
    {
        if (_placeList == null) return;
        var q = (_placeFilter.Text ?? "").Trim();
        if (_allPlaces.Count == 0) _allPlaces = GameApi.Locations(_g);
        _placeRows = _allPlaces.Where(x => q.Length == 0 ||
                x.name.Contains(q, StringComparison.OrdinalIgnoreCase) || x.county.Contains(q, StringComparison.OrdinalIgnoreCase) || x.id.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.county).ThenBy(x => x.name).Take(800).ToList();
        _placeList.Clear();
        foreach (var r in _placeRows) _placeList.AddItem($"{r.county}  /  {r.name}    [{r.type}]    {r.id}");
        SetStatus($"{_placeRows.Count} place(s).", true);
    }

    private List<(string id, string name, string county, string type)> _allPlaces = new();

    private void TeleportSelected()
    {
        var sel = _placeList.GetSelectedItems();
        if (sel.Length == 0 || sel[0] < 0 || sel[0] >= _placeRows.Count) throw new InvalidOperationException("Select a destination in the list first.");
        var r = _placeRows[sel[0]];
        GameApi.Teleport(_g, r.id);
        SetStatus($"Teleported to {r.name} ({r.county}).", true);
    }

    private Control BuildSectTab()
    {
        var page = Page("Sect");
        _sectLabel = MakeLabel("-", wrap: true);
        _sectInput = MakeEdit("points", "0", 160);
        page.AddChild(_sectLabel);
        page.AddChild(Row(MakeLabel("Contribution:"), _sectInput,
            MakeButton("Set exactly", () => { int v = GameApi.SetContribution(_g, ReadNumber(_sectInput)); SetStatus($"Sect contribution set to {v:N0}.", true); }),
            MakeButton("Add", () => { int v = GameApi.AddContribution(_g, ReadNumber(_sectInput)); SetStatus($"Sect contribution is now {v:N0}.", true); })));
        page.AddChild(Row(
            MakeButton("+1,000", () => { int v = GameApi.AddContribution(_g, 1_000); SetStatus($"Sect contribution is now {v:N0}.", true); }),
            MakeButton("+100,000", () => { int v = GameApi.AddContribution(_g, 100_000); SetStatus($"Sect contribution is now {v:N0}.", true); }),
            MakeButton("Reset to 0", () => { GameApi.SetContribution(_g, 0); SetStatus("Sect contribution set to 0.", true); })));
        page.AddChild(MakeLabel($"Add accepts negative numbers to spend points. Capped at {Edits.ContributionCap:N0}. Uses the game's own contribution ledger.", UiType.Tier.Caption, wrap: true));
        page.AddChild(new HSeparator());
        page.AddChild(Row(MakeButton("Clear missed-duty strikes", () => { GameApi.ClearDutyStrikes(_g); SetStatus("Duty strikes cleared and this month's duty marked done.", true); })));
        return page;
    }

    private Control BuildFavorTab()
    {
        var page = Page("Favor");
        page.AddChild(MakeLabel("How much each person likes you (range -350 to 350). Search a name, pick them, type a value, Set.", UiType.Tier.Caption, wrap: true));
        _favorSearch = MakeEdit("name (empty = everyone)", "", 240);
        _favorSearch.TextSubmitted += _ => Safe(SearchFavor);
        _favorInput = MakeEdit("favor", "0", 110);
        _favorList = NewList(330);
        _favorLabel = MakeLabel("Nobody selected.");
        page.AddChild(Row(_favorSearch, MakeButton("Search", () => Safe(SearchFavor))));
        page.AddChild(_favorList);
        page.AddChild(_favorLabel);
        page.AddChild(Row(MakeLabel("Favor:"), _favorInput,
            MakeButton("Set", () => Safe(() => ApplyFavor(ReadNumber(_favorInput)))),
            MakeButton("Max", () => Safe(() => ApplyFavor(Edits.FavorMax))),
            MakeButton("Min", () => Safe(() => ApplyFavor(Edits.FavorMin))),
            MakeButton("Zero", () => Safe(() => ApplyFavor(0)))));
        return page;
    }

    private void SearchFavor()
    {
        var q = (_favorSearch.Text ?? "").Trim();
        var all = GameApi.FavorList(_g);
        _favorHits = all.Where(x => q.Length == 0 || x.name.Contains(q, StringComparison.OrdinalIgnoreCase) || x.id.Contains(q, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(x => x.name).Take(300).ToList();
        _favorList.Clear();
        foreach (var h in _favorHits) _favorList.AddItem($"{h.name}    favor {h.value}    [{h.id}]");
        SetStatus(_favorHits.Count == 0 ? "No one found (you only have favor records with people you have met)." : $"{_favorHits.Count} person(s).", _favorHits.Count > 0);
    }

    private void ApplyFavor(long value)
    {
        var sel = _favorList.GetSelectedItems();
        if (sel.Length == 0 || sel[0] < 0 || sel[0] >= _favorHits.Count) throw new InvalidOperationException("Select a person in the list first.");
        var h = _favorHits[sel[0]];
        int applied = GameApi.SetFavor(_g, h.id, value);
        SetStatus($"{h.name}: favor set to {applied}.", true);
        var idx = sel[0];
        _favorHits[idx] = (h.id, h.name, applied);
        _favorList.SetItemText(idx, $"{h.name}    favor {applied}    [{h.id}]");
    }

    private static double ReadDouble(LineEdit edit)
    {
        var text = edit.Text.Replace(",", "").Replace(" ", "").Trim();
        if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) || double.IsNaN(v) || double.IsInfinity(v))
            throw new InvalidOperationException($"\"{edit.Text}\" is not a number.");
        return v;
    }

    private static ItemList NewList(float minHeight)
    {
        return Style(new ItemList
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, minHeight),
            SelectMode = ItemList.SelectModeEnum.Single,
        });
    }

    // ================================================================= actions

    private static long ReadNumber(LineEdit edit)
    {
        var text = edit.Text.Replace(",", "").Replace(" ", "").Trim();
        if (!long.TryParse(text, out var value)) throw new InvalidOperationException($"\"{edit.Text}\" is not a whole number.");
        return value;
    }

    private void SearchRealms() => Fill(_realmList, ref _realmHits, GameApi.SearchRealms(_g, _realmSearch.Text));

    private void Fill(ItemList list, ref List<DebugConsoleEntry> store, List<DebugConsoleEntry> hits)
    {
        store = hits.Take(MaxResults).ToList();
        list.Clear();
        foreach (var e in store) list.AddItem($"{e.Name}    [{e.Id}]    {e.Source}");
        SetStatus(hits.Count == 0 ? "No matches." :
            hits.Count > MaxResults ? $"{hits.Count} matches, showing the first {MaxResults}. Narrow the search." : $"{hits.Count} match(es).", hits.Count > 0);
    }

    private static DebugConsoleEntry Selected(ItemList list, List<DebugConsoleEntry> hits)
    {
        var sel = list.GetSelectedItems();
        if (sel.Length == 0 || sel[0] < 0 || sel[0] >= hits.Count) throw new InvalidOperationException("Select an entry in the list first.");
        return hits[sel[0]];
    }

    private void GiveSelectedItem()
    {
        var sel = _itemList.GetSelectedItems();
        if (sel.Length == 0 || sel[0] < 0 || sel[0] >= _itemRows.Count) throw new InvalidOperationException("Select an item in the list first.");
        long count = ReadNumber(_itemCount);
        if (count < 1 || count > 99_999) throw new InvalidOperationException("Count must be between 1 and 99999.");
        var (ok, message) = GameApi.Give(_g, _itemRows[sel[0]].Id, (int)count);
        SetStatus(message, ok);
    }

    private void ApplySelected(ItemList list, List<DebugConsoleEntry> hits, Func<GameBootstrap, string, (bool ok, string message)> action)
    {
        var entry = Selected(list, hits);
        var (ok, message) = action(_g, entry.Id);
        SetStatus(message, ok);
    }

    // ================================================================= live display

    /// <summary>Updates the read-only numbers (called twice a second while the menu is open). Never touches text boxes you are typing in.</summary>
    public void RefreshLive()
    {
        if (_stones == null) return; // problem screen
        try { RefreshLiveCore(); }
        catch (Exception e)
        {
            // A display hiccup (e.g. mid-load state) must not take the whole menu down; it retries on the next tick.
            if (_lastRefreshError != e.Message) GD.PrintErr("[CheatMenu] live refresh: " + e);
            _lastRefreshError = e.Message;
        }
    }

    private string _lastRefreshError;

    private void RefreshLiveCore()
    {
        var p = GameApi.Player(_g);
        var c = GameApi.Content(_g);
        if (p == null || c == null)
        {
            _stones.Text = "No game in progress.";
            _karma.Text = "Current karma: -";
            RefreshCrafts(null, null);
            foreach (var l in _trackLabels.Values) l.Text = "-";
            return;
        }

        _stones.Text = $"Spirit stones: {p.SpiritStones:N0}";
        _karma.Text = $"Current karma: {p.Karma:N0}";
        RefreshCrafts(p, c.CraftModel);

        _trackLabels[GameApi.Main].Text = (GameApi.BodyIsMain(p) ? "Body (your main track)" : "Main cultivation") +
            $":  {GameApi.StageText(c, p.Realm, p.RealmStage)}    {p.CultivationPoints:N0} / {Req(GameApi.Required(p, c, GameApi.Main))}";

        foreach (var track in new[] { GameApi.Body, GameApi.Spirit })
        {
            if (!GameApi.HasBar(p, track))
            {
                _trackLabels[track].Text = $"{TrackName(track)}:  (no separate bar for this character)";
                continue;
            }
            var bar = Xgame.Domain.Cultivation.TrackBarRules.Of(p, track, c.CultivationModel);
            _trackLabels[track].Text = $"{TrackName(track)}:  {GameApi.StageText(c, bar.Realm, bar.Stage)}    {bar.Points:N0} / {Req(GameApi.Required(p, c, track))}";
        }

        RefreshStats(p);
        RefreshVitals();
        RefreshBreakthroughLabel();
        RefreshSect();
        RefreshLife(p);
    }

    private void RefreshStats(Xgame.Domain.World.WorldCharacter p)
    {
        if (_hookLabel == null) return;
        _hookLabel.Text = DebugBonuses.HookOk ? "" : "Stat hook not installed (" + DebugBonuses.HookError + "). The stat boxes below will not change anything.";
        _bonusState.Text = DebugBonuses.Enabled ? "Stat bonuses: ON" : "Stat bonuses: OFF";
        var view = GameApi.Attributes(_g);
        foreach (var (key, label, read) in SheetStats)
        {
            double bonus = DebugBonuses.Get(key);
            _statLabels[key].Text = $"{label}:  sheet {(view == null ? "-" : read(view).ToString("0.##"))}    (debug bonus {bonus:0.##})";
        }
        foreach (var (stat, label) in PctStats)
        {
            string total = "";
            if (view != null)
            {
                if (stat == Xgame.Domain.World.CharacterModifiers.InsightPct) total = $"    sheet {view.Insight?.Value:0.##}";
                else if (stat == Xgame.Domain.World.CharacterModifiers.VitalityCapPct) total = $"    sheet {view.VitalityCap?.Value:0.##}";
                else total = $"    sheet {view.FocusCap?.Value:0.##}";
            }
            _pctLabels[stat].Text = $"{label}:{total}    (debug +{Edits.DebugPctOf(p, stat)}%)";
        }
    }

    private void RefreshVitals()
    {
        if (_vitLabel == null) return;
        var (vit, vitCap, foc, focCap) = GameApi.Vitals(_g);
        _vitLabel.Text = $"HP: {vit:N0} / {vitCap:N0}        Focus: {foc:N0} / {focCap:N0}        Keep-full: {(GameApi.KeepFull ? "ON" : "off")}";
    }

    private void RefreshSect()
    {
        if (_sectLabel == null) return;
        var name = GameApi.SectName(_g);
        _sectLabel.Text = name == null ? "You are not in a sect." :
            $"Sect: {UiText.T(name, "")}    Contribution points: {GameApi.Contribution(_g):N0}    Missed-duty strikes: {GameApi.DutyStrikes(_g)}";
    }

    private void RefreshLife(Xgame.Domain.World.WorldCharacter p)
    {
        if (_lifeLabel == null) return;
        int life = GameApi.Lifespan(_g);
        _lifeLabel.Text = $"Age: {p.AgeYears} years    Maximum lifespan: {life} years    Years left: {life - p.AgeYears}    (bonus years in ledger: {p.LongevityBonusYears})";
        if (_whereLabel != null) _whereLabel.Text = "You are at: " + GameApi.LocationName(_g, GameApi.CurrentLocation(_g) ?? "");
    }

    private static string Req(int required) => required == int.MaxValue ? "no limit" : required.ToString("N0");

    /// <summary>Puts the current values into the number boxes when the menu opens, so you start from what you have now.</summary>
    private void PrefillInputs()
    {
        var p = GameApi.Player(_g);
        var c = GameApi.Content(_g);
        if (p == null || c == null || _stoneInput == null) return;
        EnsureItems();
        EnsureBooks();
        _ageInput.Text = p.AgeYears.ToString();
        _lifeInput.Text = GameApi.Lifespan(_g).ToString();
        _allPlaces = GameApi.Locations(_g); RebuildPlaces();
        _sectInput.Text = GameApi.Contribution(_g).ToString();
        foreach (var (key, _, _) in SheetStats) _statInputs[key].Text = DebugBonuses.Get(key).ToString("0.##");
        foreach (var (stat, _) in PctStats) _pctInputs[stat].Text = Edits.DebugPctOf(p, stat).ToString();
        _stoneInput.Text = p.SpiritStones.ToString();
        _trackInputs[GameApi.Main].Text = p.CultivationPoints.ToString();
        foreach (var track in new[] { GameApi.Body, GameApi.Spirit })
            _trackInputs[track].Text = GameApi.HasBar(p, track)
                ? Xgame.Domain.Cultivation.TrackBarRules.Of(p, track, c.CultivationModel).Points.ToString()
                : "0";
    }
}
