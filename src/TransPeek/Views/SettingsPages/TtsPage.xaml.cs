// TTS Speech settings (Manh 2026-11-16, mirrors the mac audio tab):
// Service (system built-in), Preferences (English accent, default
// speech rate, auto-play source/translation), Voices (EN / VI — the
// exact voice per language), and a Test row to hear a voice. No
// "target accent" row: the per-language voice pickers in Voices
// already cover it (Manh cancelled it 2026-11-16).

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TransPeek.Core.Settings;
using TransPeek.Core.Translation;
using TransPeek.OnPage;
using TransPeek.Services;
using Windows.Media.SpeechSynthesis;
using Windows.System;

namespace TransPeek.Views.SettingsPages;

public sealed partial class TtsPage : Page
{
    private Action? _onSaved;
    // True from construction (like FastReadWindow): init-time
    // ValueChanged events must not write settings or touch UI.
    private bool _loading = true;
    // True while this page sets the rate slider from an outside
    // change (two-way sync): the ValueChanged handler must not
    // write the same value back and re-fire the event.
    private bool _syncingRate;
    private SystemSpeechService? _testSpeech;

    public TtsPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _onSaved = e.Parameter as Action;
        _loading = true;
        var s = App.Settings;
        SelectComboByTag(TtsServiceCombo, s.TtsService);
        PopulateEnglishAccents(s.EnglishAccent);
        // The slider range lives here, not in XAML (Min→Max→Step):
        // a fractional Minimum in markup coerces Value during
        // LoadComponent and fires ValueChanged before
        // SpeechRateValueText exists. _loading is already true,
        // so those init events are swallowed below.
        SpeechRateSlider.Minimum = 0.5;
        SpeechRateSlider.Maximum = 4;
        SpeechRateSlider.StepFrequency = 0.1;
        SpeechRateSlider.Value = Math.Clamp(s.SpeechRate, SpeechRateSlider.Minimum, SpeechRateSlider.Maximum);
        SpeechRateValueText.Text = $"{SpeechRateSlider.Value:0.0}x";
        App.Settings.SpeechRateChanged += OnSpeechRateChangedElsewhere;
        AutoPlaySourceToggle.IsOn = s.AutoPlaySource;
        AutoPlayTranslationToggle.IsOn = s.AutoPlayTranslation;
        PopulateVoices(EnglishVoiceCombo, "en", s.EnglishVoiceId);
        PopulateVoices(VietnameseVoiceCombo, "vi", s.VietnameseVoiceId);
        BuildListeningLanguages();
        TestLanguageCombo.SelectedIndex = 0;
        BuildHighlightColors();
        _loading = false;
    }

    protected override void OnNavigatedFrom(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        App.Settings.SpeechRateChanged -= OnSpeechRateChangedElsewhere;
    }

    private void Save()
    {
        if (_loading)
            return;
        SettingsStore.Save(App.Settings);
        _onSaved?.Invoke();
    }

    /// <summary>Does a voice language belong to a language prefix?
    /// Matches the bare code ("en") as well as a region tag ("en-US",
    /// "en-GB"). The old StartsWith(prefix + "-") missed voices whose
    /// Language is just the bare code, so a newly installed voice did
    /// not show up after Refresh (Manh 2026-11-16).</summary>
    private static bool MatchesLanguagePrefix(string language, string prefix)
        => language.Equals(prefix, StringComparison.OrdinalIgnoreCase)
        || language.StartsWith(prefix + "-", StringComparison.OrdinalIgnoreCase);

    /// <summary>English accents = the distinct Language tags of the
    /// installed English voices (en-US, en-GB, ...). The tag is both
    /// the display text and the saved value. Falls back to en-US when
    /// no English voice is installed.</summary>
    private void PopulateEnglishAccents(string selected)
    {
        var accents = SystemSpeechService.InstalledVoices
            .Where(v => MatchesLanguagePrefix(v.Language, "en"))
            .Select(v => v.Language)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(a => a, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (accents.Count == 0)
            accents = ["en-US"];
        EnglishAccentCombo.Items.Clear();
        foreach (var accent in accents)
            EnglishAccentCombo.Items.Add(new ComboBoxItem { Content = accent, Tag = accent });
        SelectComboByTag(EnglishAccentCombo, selected);
    }

    /// <summary>Voice picker for one language: "System default" first
    /// (Tag ""), then the installed voices for THAT language by display
    /// name (Manh 2026-11-16: the EN and VI pickers must NOT both show
    /// the same all-voices list — that was confusing. Each picker shows
    /// only its own language; the full list lives under a separate
    /// "All voices" button below). The Tag is the voice Id, saved to
    /// settings.</summary>
    private void PopulateVoices(ComboBox combo, string languagePrefix, string? selectedId)
    {
        combo.Items.Clear();
        combo.Items.Add(new ComboBoxItem
        {
            Content = AppStrings.Get("Settings.Tts.SystemDefaultVoice", "System default"),
            Tag = "",
        });
        foreach (var voice in SystemSpeechService.InstalledVoices)
        {
            if (!MatchesLanguagePrefix(voice.Language, languagePrefix))
                continue;
            combo.Items.Add(new ComboBoxItem { Content = voice.DisplayName, Tag = voice.Id });
        }
        SelectComboByTag(combo, selectedId ?? "");
    }

    private void OnServiceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TtsServiceCombo.SelectedItem is ComboBoxItem item && item.Tag is string id)
        {
            App.Settings.TtsService = id;
            Save();
        }
    }

    private void OnEnglishAccentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (EnglishAccentCombo.SelectedItem is ComboBoxItem item && item.Tag is string accent)
        {
            App.Settings.EnglishAccent = accent;
            Save();
        }
    }

    private void OnSpeechRateChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        // The text update sits after the guard: at init time this
        // handler can fire before SpeechRateValueText exists.
        if (_loading || _syncingRate)
            return;
        SpeechRateValueText.Text = $"{e.NewValue:0.0}x";
        if (Math.Abs(App.Settings.SpeechRate - e.NewValue) > 0.001)
        {
            App.Settings.SpeechRate = e.NewValue;
            Save();
        }
    }

    // The rate changed somewhere else (a Read slider): follow the
    // latest value instead of keeping this slider's stale position.
    private void OnSpeechRateChangedElsewhere()
    {
        var rate = App.Settings.SpeechRate;
        if (Math.Abs(SpeechRateSlider.Value - rate) > 0.001)
        {
            _syncingRate = true;
            SpeechRateSlider.Value = Math.Clamp(rate, SpeechRateSlider.Minimum, SpeechRateSlider.Maximum);
            SpeechRateValueText.Text = $"{SpeechRateSlider.Value:0.0}x";
            _syncingRate = false;
        }
    }

    private void OnAutoPlaySourceToggled(object sender, RoutedEventArgs e)
    {
        App.Settings.AutoPlaySource = AutoPlaySourceToggle.IsOn;
        Save();
    }

    private void OnAutoPlayTranslationToggled(object sender, RoutedEventArgs e)
    {
        App.Settings.AutoPlayTranslation = AutoPlayTranslationToggle.IsOn;
        Save();
    }

    // Listening languages: one toggle per candidate language from
    // the hybrid set (formula + installed voices), all on by
    // default (Auto). Toggling writes the explicit chosen set
    // (all off = empty list = no auto-switching, one voice).
    private void BuildListeningLanguages()
    {
        ListeningLanguagesPanel.Children.Clear();
        var candidates = App.Settings.EffectiveListeningLanguages(
            SystemSpeechService.InstalledVoiceLanguages);
        // Show every candidate even when an explicit set excludes
        // some: union of the hybrid set and the chosen set.
        var shown = candidates
            .Union(App.Settings.ListeningLanguages ?? [])
            .OrderBy(code => LanguageDisplayName(code))
            .ToList();
        foreach (var code in shown)
        {
            var toggle = new ToggleSwitch
            {
                Header = LanguageDisplayName(code),
                Tag = code,
                OnContent = "On",
                OffContent = "Off",
                IsOn = candidates.Contains(code),
            };
            toggle.Toggled += OnListeningLanguageToggled;
            ListeningLanguagesPanel.Children.Add(toggle);
        }
    }

    // Display name for a language code (English name from the
    // supported-languages table, else the code itself).
    private static string LanguageDisplayName(string code) =>
        LanguageCode.Supported
            .FirstOrDefault(entry => entry.Code == code).EnglishName
        ?? code.ToUpperInvariant();

    private void OnListeningLanguageToggled(object sender, RoutedEventArgs e)
    {
        if (_loading)
            return;
        App.Settings.ListeningLanguages = ListeningLanguagesPanel.Children
            .OfType<ToggleSwitch>()
            .Where(toggle => toggle.IsOn)
            .Select(toggle => (string)toggle.Tag)
            .ToList();
        Save();
    }

    private void OnEnglishVoiceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (EnglishVoiceCombo.SelectedItem is ComboBoxItem item && item.Tag is string id)
        {
            App.Settings.EnglishVoiceId = string.IsNullOrEmpty(id) ? null : id;
            Save();
        }
    }

    private void OnVietnameseVoiceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (VietnameseVoiceCombo.SelectedItem is ComboBoxItem item && item.Tag is string id)
        {
            App.Settings.VietnameseVoiceId = string.IsNullOrEmpty(id) ? null : id;
            Save();
        }
    }

    /// <summary>Open Windows Settings → Language &amp; region so the
    /// user can add a voice (Manh 2026-11-16: the old target,
    /// Accessibility → Narrator, was wrong — TTS voices come from
    /// Windows language packs, so adding a voice means adding its
    /// language in Language &amp; region, then Refresh here. This is
    /// the only button for it now; the separate "Open Windows
    /// Settings" button that opened the same place is gone).</summary>
    private async void OnAddVoices(object sender, RoutedEventArgs e)
        => await Launcher.LaunchUriAsync(new Uri("ms-settings:regionlanguage"));

    /// <summary>Show (or hide) the full list of every installed voice
    /// in the AllVoicesListView. The EN / VI pickers above show only
    /// their own language; this is the separate "All voices" list
    /// (Manh 2026-11-16: the two pickers must not both show the same
    /// all-voices list). Read-only — it only shows what Windows has
    /// installed; to pick a voice, use the EN / VI picker.</summary>
    private void OnShowAllVoices(object sender, RoutedEventArgs e)
    {
        if (AllVoicesListView.Visibility == Visibility.Visible)
        {
            AllVoicesListView.Visibility = Visibility.Collapsed;
            return;
        }
        PopulateAllVoices();
        AllVoicesListView.Visibility = Visibility.Visible;
    }

    private void PopulateAllVoices()
    {
        AllVoicesListView.Items.Clear();
        foreach (var voice in SystemSpeechService.InstalledVoices)
        {
            AllVoicesListView.Items.Add(new TextBlock
            {
                Text = $"{voice.DisplayName} ({voice.Language})",
            });
        }
    }

    /// <summary>Re-read the installed voices (English accents + both
    /// voice pickers). The lists are only populated when the page is
    /// navigated to, so a voice installed via "Add voices" while this
    /// tab is open would not show up until the user clicks Refresh
    /// (Manh 2026-11-16: installed a voice, list did not update).
    /// Sets _loading while repopulating so the SelectionChanged
    /// handlers do not fire Save() (and its "settings saved" toast)
    /// for a programmatic re-select (Manh 2026-11-16: Refresh showed
    /// a save toast but the new voice was not in the list).</summary>
    private void OnRefreshVoices(object sender, RoutedEventArgs e)
    {
        _loading = true;
        try
        {
            var s = App.Settings;
            PopulateEnglishAccents(s.EnglishAccent);
            PopulateVoices(EnglishVoiceCombo, "en", s.EnglishVoiceId);
            PopulateVoices(VietnameseVoiceCombo, "vi", s.VietnameseVoiceId);
            if (AllVoicesListView.Visibility == Visibility.Visible)
                PopulateAllVoices();
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Play the test text in the chosen test language, using
    /// the voice/rate the user just picked (PickVoice reads the saved
    /// settings). A second click stops it.</summary>
    private async void OnPlayTest(object sender, RoutedEventArgs e)
    {
        var text = TestTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(text))
            return;
        var lang = TestLanguageCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag
            ? tag
            : "en";
        _testSpeech ??= new SystemSpeechService();
        await _testSpeech.SpeakAsync(text, lang);
    }

    private void OnStopTest(object sender, RoutedEventArgs e)
        => _testSpeech?.Stop();

    private static void SelectComboByTag(ComboBox combo, string tag)
    {
        foreach (var item in combo.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(item.Tag as string, tag, StringComparison.Ordinal))
            {
                combo.SelectedItem = item;
                return;
            }
        }
        if (combo.Items.Count > 0)
            combo.SelectedIndex = 0;
    }

    // --- Highlight colors (on-page overlay, bước 5; spec
    // HIGHLIGHT_COLORS_UX_SPEC §1) ---

    // One layer's row, in spec order (Underline, Line, Word,
    // Sentence, Paragraph, Block). GetHex/SetHex + GetShown/SetShown
    // read/write App.Settings directly; DefaultHex is the spec
    // default (Block + Line shown default ON — step 1 ships them on,
    // see AppSettings). HowItWorksKey is only set for Line +
    // Paragraph (their popovers have a "How it works" section).
    // DisplayName/Description/Info/HowItWorksText are the resw
    // values, verbatim (this round): the unpackaged lookup returns
    // "" (see AppStrings), so these fallbacks are what the UI shows
    // — never an empty row or popover. Their wording is
    // temporarily-correct text; a later round reviews it against
    // the final code behaviour (TASK_QUEUE debt).
    private sealed record HighlightLayer(
        string Key,
        string DisplayName,
        string Description,
        string Info,
        string DefaultHex,
        bool DefaultShown,
        Func<string> GetHex,
        Action<string> SetHex,
        Func<bool> GetShown,
        Action<bool> SetShown,
        string? HowItWorksKey,
        string? HowItWorksText);

    private static readonly HighlightLayer[] HighlightLayers =
    [
        new("Underline", "Underline",
            "A solid 2.5 pt line under the word and sentence being read.",
            "A thin line under the word and sentence being read, in the underline color. It shows even when the fills are off, so you can use it instead of the fills. No rectangle, so no hard edge.",
            "#5666F0", true,
            () => App.Settings.HighlightUnderlineHex, v => App.Settings.HighlightUnderlineHex = v,
            () => App.Settings.HighlightUnderlineShown, v => App.Settings.HighlightUnderlineShown = v,
            null, null),
        new("Line", "Vertical line",
            "A solid 1.75 pt bar left of the block, as tall as the unit it follows.",
            "A thin vertical bar left of the block, as tall as the unit it follows (see 'Line follows': sentence / paragraph / block). It helps the eye find the unit being read at a glance.",
            "#8CBFFF", true,
            () => App.Settings.HighlightLineHex, v => App.Settings.HighlightLineHex = v,
            () => App.Settings.HighlightLineShown, v => App.Settings.HighlightLineShown = v,
            "Settings.Tts.HighlightLineHowItWorks",
            "The 'Line follows' picker chooses Sentence, Paragraph or Block (default Sentence). Fallback: chosen unit → sentence → cluster, never block. No frame means no bar. The bar still follows its unit even when that unit's fill is off."),
        new("Word", "Word",
            "The background of the word being spoken.",
            "Highlights the word being spoken. It needs the app to provide the word's position (TextPattern.GetBoundingRectangles); if the app does not provide it, the word highlight is skipped.",
            "#5666F0", true,
            () => App.Settings.HighlightWordHex, v => App.Settings.HighlightWordHex = v,
            () => App.Settings.HighlightWordShown, v => App.Settings.HighlightWordShown = v,
            null, null),
        new("Sentence", "Sentence",
            "The background of the sentence being read.",
            "Highlights the sentence containing the word being spoken. It needs the app to provide the sentence's position; if the app does not provide it, the sentence highlight is skipped.",
            "#ABB3FE", false,
            () => App.Settings.HighlightSentenceHex, v => App.Settings.HighlightSentenceHex = v,
            () => App.Settings.HighlightSentenceShown, v => App.Settings.HighlightSentenceShown = v,
            null, null),
        new("Paragraph", "Paragraph",
            "The background of the cluster of sentences around the current one.",
            "Highlights the paragraph containing the current sentence. A paragraph is detected by a blank line, a single line break, or an indented line. If the block has no paragraph break, the cluster is not shown — the block has its own Show toggle.",
            "#FFC2D1", false,
            () => App.Settings.HighlightParagraphHex, v => App.Settings.HighlightParagraphHex = v,
            () => App.Settings.HighlightParagraphShown, v => App.Settings.HighlightParagraphShown = v,
            "Settings.Tts.HighlightParagraphHowItWorks",
            "A cluster is the group of sentences around the current one: split by a blank line, a single line break, or an indented next sentence (a tab or 2+ spaces at its start; 1 space does not count). A block with no paragraph break has no cluster fill — use the block's Show toggle to fill the whole block."),
        new("Block", "Block",
            "The background of the whole text block being read.",
            "Highlights the whole text block being read. It is always available when a block is detected.",
            "#BFF2B3", true,
            () => App.Settings.HighlightBlockHex, v => App.Settings.HighlightBlockHex = v,
            () => App.Settings.HighlightBlockShown, v => App.Settings.HighlightBlockShown = v,
            null, null),
    ];

    // The live controls of one built row (for RefreshHighlightRow —
    // the row is updated in place, never rebuilt, so an open color
    // picker flyout is not destroyed by a color change).
    private sealed class HighlightRowControls
    {
        public required HighlightLayer Layer { get; init; }
        public required Windows.UI.Color DefaultColor { get; init; }
        public required TextBlock HexLabel { get; init; }
        public required Border WellBorder { get; init; }
        public required ToggleSwitch ShownToggle { get; init; }
        public required List<(Ellipse Ellipse, string Hex)> Swatches { get; init; }
    }

    private readonly List<HighlightRowControls> _highlightRows = [];
    private ComboBox? _lineFollowsCombo;

    // Build the 6 layer rows + the Line-follows picker + Reset all +
    // the Hide-while-scrolling toggle into HighlightColorsPanel.
    // Runs on every navigation (the panel is cleared first, so a
    // second visit does not duplicate the rows).
    private void BuildHighlightColors()
    {
        HighlightColorsPanel.Children.Clear();
        _highlightRows.Clear();
        _lineFollowsCombo = null;
        foreach (var layer in HighlightLayers)
            HighlightColorsPanel.Children.Add(BuildHighlightRow(layer));
        var resetAllButton = new Button
        {
            Content = AppStrings.Get("Settings.Tts.HighlightResetAll", "Reset all to default"),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        resetAllButton.Click += (_, _) => ResetAllHighlightColors();
        HighlightColorsPanel.Children.Add(resetAllButton);
        var hideToggle = new ToggleSwitch
        {
            Header = AppStrings.Get("Settings.Tts.HighlightHideWhileScrolling", "Hide highlights while scrolling"),
            OnContent = "On",
            OffContent = "Off",
            IsOn = App.Settings.HighlightHideWhileScrolling,
        };
        hideToggle.Toggled += (_, _) =>
        {
            App.Settings.HighlightHideWhileScrolling = hideToggle.IsOn;
            Save();
        };
        HighlightColorsPanel.Children.Add(hideToggle);
    }

    // One layer's row: name, info ("i") popover, hex (display
    // only), Show/Hide toggle, color well (a button whose flyout
    // holds the native ColorPicker), Reset — with 6 preset swatches
    // below it and the description below the swatches (Manh
    // 2026-12-11: right of the swatches looked cluttered).
    // The Vertical line row also gets the "Line follows" picker below
    // its description.
    private StackPanel BuildHighlightRow(HighlightLayer layer)
    {
        // The holder is assigned at the end of this method; the
        // handlers below only run on user clicks, by which time it
        // is set (no Tag round-trip needed).
        HighlightRowControls? holder = null;
        var row = new StackPanel { Spacing = 4 };
        var nameBlock = new StackPanel();
        // The info ("i") button sits right after the name (this
        // round): it explains the title, so it belongs next to it —
        // in the right-hand controls cluster it read as one more
        // control button (i | hex | Show/Hide | color | Reset).
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new TextBlock
        {
            Text = AppStrings.Get($"Settings.Tts.Highlight{layer.Key}Name", layer.DisplayName),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        });
        titleRow.Children.Add(BuildInfoButton(layer));
        nameBlock.Children.Add(titleRow);
        // The description sits below the preset swatches (Manh
        // 2026-12-11: right of the swatches looked cluttered).
        var description = new TextBlock
        {
            Text = AppStrings.Get($"Settings.Tts.Highlight{layer.Key}Description", layer.Description),
            FontSize = 12,
            Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0x80, 0x80, 0x80)),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var hexLabel = new TextBlock
        {
            FontFamily = new FontFamily("Consolas"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        controls.Children.Add(hexLabel);
        var shownToggle = new ToggleSwitch
        {
            OnContent = AppStrings.Get("Settings.Tts.HighlightShow", "Show"),
            OffContent = AppStrings.Get("Settings.Tts.HighlightHide", "Hide"),
            IsOn = layer.GetShown(),
        };
        shownToggle.Toggled += (_, _) =>
        {
            layer.SetShown(shownToggle.IsOn);
            Save();
        };
        controls.Children.Add(shownToggle);
        var wellBorder = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(4),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0x80, 0x80, 0x80)),
            BorderThickness = new Thickness(1),
        };
        var wellButton = new Button
        {
            Content = wellBorder,
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
        };
        wellButton.Flyout = BuildColorPickerFlyout(layer, () => holder);
        controls.Children.Add(wellButton);
        var resetButton = new Button
        {
            Content = AppStrings.Get("Settings.Tts.HighlightReset", "Reset"),
        };
        resetButton.Click += (_, _) =>
        {
            // Per-row Reset restores the color only (spec §1) — the
            // shown flag is the user's own toggle, not reset here.
            layer.SetHex(layer.DefaultHex);
            Save();
            RefreshHighlightRow(holder);
        };
        controls.Children.Add(resetButton);
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(nameBlock, 0);
        Grid.SetColumn(controls, 1);
        grid.Children.Add(nameBlock);
        grid.Children.Add(controls);
        row.Children.Add(grid);
        var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var swatchControls = new List<(Ellipse Ellipse, string Hex)>();
        foreach (var presetHex in OnPageHighlightStyle.PresetHexes)
        {
            var ellipse = new Ellipse
            {
                Width = 20,
                Height = 20,
                Fill = new SolidColorBrush(OnPageHighlightStyle.ColorOf(presetHex, 0, 0, 0)),
            };
            var swatch = new Button
            {
                Content = ellipse,
                Padding = new Thickness(0),
                MinWidth = 0,
                MinHeight = 0,
            };
            swatch.Click += (_, _) =>
            {
                layer.SetHex(presetHex);
                Save();
                RefreshHighlightRow(holder);
            };
            swatches.Children.Add(swatch);
            swatchControls.Add((ellipse, presetHex));
        }
        // Swatches on their own row, description below them (Manh
        // 2026-12-11: side-by-side looked cluttered).
        row.Children.Add(swatches);
        row.Children.Add(description);
        if (layer.Key == "Line")
            row.Children.Add(BuildLineFollowsRow());
        var holderBuilt = new HighlightRowControls
        {
            Layer = layer,
            // The layer's default color (a bad stored hex falls back
            // to it, same as the overlay — never black).
            DefaultColor = OnPageHighlightStyle.ColorOf(layer.DefaultHex, 0, 0, 0),
            HexLabel = hexLabel,
            WellBorder = wellBorder,
            ShownToggle = shownToggle,
            Swatches = swatchControls,
        };
        holder = holderBuilt;
        _highlightRows.Add(holderBuilt);
        RefreshHighlightRow(holderBuilt);
        return row;
    }

    // The info ("i") button + its popover: the layer's explanation
    // (the spec's English wording, verbatim) and, for Vertical line
    // + Paragraph, a "How it works" section (spec §2).
    private Button BuildInfoButton(HighlightLayer layer)
    {
        var content = new StackPanel { MaxWidth = 320, Spacing = 4 };
        content.Children.Add(new TextBlock
        {
            Text = AppStrings.Get($"Settings.Tts.Highlight{layer.Key}Info", layer.Info),
            TextWrapping = TextWrapping.Wrap,
        });
        if (layer.HowItWorksKey is not null)
        {
            content.Children.Add(new TextBlock
            {
                Text = AppStrings.Get("Settings.Tts.HighlightHowItWorks", "How it works"),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 0),
            });
            content.Children.Add(new TextBlock
            {
                Text = AppStrings.Get(layer.HowItWorksKey, layer.HowItWorksText ?? ""),
                TextWrapping = TextWrapping.Wrap,
            });
        }
        return new Button
        {
            Content = "i",
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Flyout = new Flyout { Content = content },
        };
    }

    // The color well's flyout: the native ColorPicker, no opacity
    // (spec §3); hex input visible so a #RRGGBB value can be typed
    // or pasted (Manh 2026-12-11). Picking updates the setting +
    // the row live; the save happens once when the flyout closes
    // (a drag would otherwise write settings.json on every step).
    private Flyout BuildColorPickerFlyout(HighlightLayer layer, Func<HighlightRowControls?> getHolder)
    {
        var defaultColor = OnPageHighlightStyle.ColorOf(layer.DefaultHex, 0, 0, 0);
        var picker = new ColorPicker
        {
            Color = OnPageHighlightStyle.ColorOf(layer.GetHex(), defaultColor.R, defaultColor.G, defaultColor.B),
            IsAlphaEnabled = false,
            IsHexInputVisible = true,
            IsColorChannelTextInputVisible = false,
            IsAlphaTextInputVisible = false,
            IsColorSliderVisible = true,
            ColorSpectrumShape = ColorSpectrumShape.Box,
        };
        picker.ColorChanged += (_, args) =>
        {
            layer.SetHex(OnPageHighlightStyle.HexOf(args.NewColor));
            RefreshHighlightRow(getHolder());
        };
        var flyout = new Flyout { Content = picker };
        flyout.Closed += (_, _) => Save();
        return flyout;
    }

    // The "Line follows" picker below the Vertical line row (spec
    // §4): Sentence / Paragraph / Block, default Sentence.
    private StackPanel BuildLineFollowsRow()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new TextBlock
        {
            Text = AppStrings.Get("Settings.Tts.HighlightLineFollows", "Line follows"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var combo = new ComboBox();
        foreach (var unit in new[] { "Sentence", "Paragraph", "Block" })
            combo.Items.Add(new ComboBoxItem
            {
                Content = AppStrings.Get($"Settings.Tts.Highlight{unit}Name", unit),
                Tag = unit,
            });
        SelectComboByTag(combo, OnPageHighlightStyle.LineFollows);
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is ComboBoxItem item && item.Tag is string unit)
            {
                App.Settings.HighlightLineFollows = unit;
                Save();
            }
        };
        _lineFollowsCombo = combo;
        panel.Children.Add(combo);
        return panel;
    }

    // Refresh one row's live controls from the settings: the hex
    // label, the well's color, and the preset rings (the current
    // color's swatch — if any — gets the bold ring).
    private void RefreshHighlightRow(HighlightRowControls? holder)
    {
        if (holder is null)
            return;
        var layer = holder.Layer;
        var fallback = holder.DefaultColor;
        var color = OnPageHighlightStyle.ColorOf(layer.GetHex(), fallback.R, fallback.G, fallback.B);
        holder.HexLabel.Text = OnPageHighlightStyle.HexOf(color);
        holder.WellBorder.Background = new SolidColorBrush(color);
        var currentHex = OnPageHighlightStyle.HexOf(color);
        foreach (var (ellipse, hex) in holder.Swatches)
        {
            var active = string.Equals(hex, currentHex, StringComparison.OrdinalIgnoreCase);
            ellipse.Stroke = active
                ? ActiveRingBrush()
                : new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0x80, 0x80, 0x80));
            ellipse.StrokeThickness = active ? 2.5 : 1;
        }
    }

    // The ring around the active preset swatch: the theme's primary
    // text color (visible on light + dark), falling back to gray.
    private static SolidColorBrush ActiveRingBrush()
    {
        if (Application.Current.Resources.TryGetValue("TextFillColorPrimaryBrush", out var brush) && brush is SolidColorBrush solid)
            return solid;
        return new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0x80, 0x80, 0x80));
    }

    // "Reset all to default" (spec §1): the 6 colors + the 6 Show/
    // Hide toggles + Line follows back to default. The Hide-while-
    // scrolling toggle is a behavior option, not a layer default —
    // it is NOT reset here.
    private void ResetAllHighlightColors()
    {
        foreach (var layer in HighlightLayers)
        {
            layer.SetHex(layer.DefaultHex);
            layer.SetShown(layer.DefaultShown);
        }
        App.Settings.HighlightLineFollows = "Sentence";
        Save();
        // Programmatic re-selects fire Toggled/SelectionChanged —
        // hold _loading so they do not save (and toast) again each
        // (the OnRefreshVoices pattern).
        _loading = true;
        try
        {
            foreach (var holder in _highlightRows)
            {
                holder.ShownToggle.IsOn = holder.Layer.GetShown();
                RefreshHighlightRow(holder);
            }
            if (_lineFollowsCombo is not null)
                SelectComboByTag(_lineFollowsCombo, "Sentence");
        }
        finally
        {
            _loading = false;
        }
    }
}
