using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Threading;
using ArisuRobocopy.App.Services;
using ArisuRobocopy.Core.Options;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArisuRobocopy.App.ViewModels;

public sealed partial class AdvancedViewModel : ObservableObject
{
    private readonly EditorService _editor;
    private readonly DispatcherTimer _syncTimer;

    public AdvancedViewModel(EditorService editor, LocalizationService loc, SettingsService settings)
    {
        _editor = editor;
        Items = [.. OptionCatalog.All.Select(d => new OptionItemViewModel(d, editor.Job.Options))];

        View = CollectionViewSource.GetDefaultView(Items);
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(OptionItemViewModel.CategoryName)));
        View.Filter = o => o is OptionItemViewModel item && item.Matches(SearchText.Trim()) && (!ModifiedOnly || item.IsModified);

        // 合并短时间内的多次变更，避免每个按键都刷新 88 项。
        _syncTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Background, (_, _) => SyncNow(), Dispatcher.CurrentDispatcher);
        editor.Changed += (_, _) =>
        {
            _syncTimer.Stop();
            _syncTimer.Start();
        };
        loc.LanguageChanged += (_, _) =>
        {
            foreach (var item in Items)
            {
                item.RefreshTexts();
            }

            View.Refresh();
            OnPropertyChanged(nameof(Summary));
        };
        Settings = settings;
    }

    public SettingsService Settings { get; }

    public List<OptionItemViewModel> Items { get; }

    public ICollectionView View { get; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ModifiedOnly { get; set; }

    public string Summary => Loc.F("Adv.Summary", _editor.Job.Options.EnabledKeys().Count(), Items.Count);

    public string CommandPreview => Core.Command.CommandBuilder.Join(Core.Command.CommandBuilder.BuildOptionTokens(_editor.Job.Options), _editor.Job.ExtraArgs);

    public string ExtraArgs
    {
        get => _editor.Job.ExtraArgs;
        set
        {
            if (_editor.Job.ExtraArgs == value)
            {
                return;
            }

            _editor.Job.ExtraArgs = value;
            _editor.NotifyChanged();
            OnPropertyChanged();
        }
    }

    partial void OnSearchTextChanged(string value) => View.Refresh();

    partial void OnModifiedOnlyChanged(bool value) => View.Refresh();

    [RelayCommand]
    private void ResetAll()
    {
        var s = Settings.Settings;
        ExtraArgs = string.Empty;
        _editor.Job.Options.ReplaceWith(s.CreateDefaultOptions());
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    private void SyncNow()
    {
        _syncTimer.Stop();
        foreach (var item in Items)
        {
            item.Sync();
        }

        if (ModifiedOnly)
        {
            View.Refresh();
        }

        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(CommandPreview));
        OnPropertyChanged(nameof(ExtraArgs));
    }
}
