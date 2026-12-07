using ArisuRobocopy.App.Services;
using ArisuRobocopy.Core.Options;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArisuRobocopy.App.ViewModels;

/// <summary>高级参数页中的一个参数，直接读写共享的 <see cref="RobocopyOptions"/>。</summary>
public sealed partial class OptionItemViewModel : ObservableObject
{
    private readonly RobocopyOptions _options;
    private bool _syncing;

    public OptionItemViewModel(OptionDef def, RobocopyOptions options)
    {
        Def = def;
        _options = options;
        Sync();
    }

    public OptionDef Def { get; }

    public string Key => Def.Key;

    public string Syntax => Def.Syntax;

    public OptionKind Kind => Def.Kind;

    public OptionCategory Category => Def.Category;

    public string CategoryName => Loc.T("Cat." + Def.Category);

    public string Description => Loc.T("Opt." + Def.Key);

    public bool IsFlag => Def.Kind == OptionKind.Flag;

    public bool IsList => Def.Kind == OptionKind.List;

    public bool IsYesNo => Def.Kind == OptionKind.YesNo;

    public bool IsPath => Def.Kind == OptionKind.FilePath;

    /// <summary>需要输入值的参数（非开关、非列表、非 Y/N）。</summary>
    public bool HasTextValue => !IsFlag && !IsList && !IsYesNo;

    public bool Dangerous => Def.Dangerous;

    public bool RequiresAdmin => Def.RequiresAdmin;

    public string ValuePlaceholder => Def.Kind switch
    {
        OptionKind.Int => Def.RobocopyDefault is { } d ? Loc.F("Adv.Placeholder.Default", d) : "n",
        OptionKind.OptionalInt => Loc.F("Adv.Placeholder.Optional", Def.RobocopyDefault ?? "n"),
        OptionKind.Size => "10M",
        OptionKind.OptionalSize => Loc.F("Adv.Placeholder.Optional", "10G"),
        OptionKind.AgeOrDate => Loc.T("Adv.Placeholder.AgeDate"),
        OptionKind.Letters => Def.AllowedChars ?? string.Empty,
        OptionKind.TimeRange => "2200-0600",
        OptionKind.FilePath => Loc.T("Adv.Placeholder.Path"),
        _ => string.Empty,
    };

    public static IReadOnlyList<string> YesNoChoices { get; } = ["", "Y", "N"];

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLocked { get; private set; }

    [ObservableProperty]
    public partial string StateText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ErrorText { get; private set; } = string.Empty;

    public bool HasState => StateText.Length > 0;

    public bool HasError => ErrorText.Length > 0;

    /// <summary>与新建任务默认值不同。</summary>
    public bool IsModified => _options.IsSet(Def.Key);

    partial void OnIsEnabledChanged(bool value)
    {
        if (_syncing)
        {
            return;
        }

        Apply();
    }

    partial void OnValueChanged(string value)
    {
        if (_syncing)
        {
            return;
        }

        if (!IsFlag && !IsEnabled && value.Trim().Length > 0)
        {
            // 输入值时自动启用。
            _syncing = true;
            IsEnabled = true;
            _syncing = false;
        }

        Apply();
    }

    [RelayCommand]
    private void Reset()
    {
        _options.Unset(Def.Key);
    }

    [RelayCommand]
    private void BrowsePath()
    {
        var path = DialogService.PickSave(Loc.T("Filter.Log"), "robocopy.log");
        if (path is not null)
        {
            Value = path;
        }
    }

    private void Apply()
    {
        if (IsList)
        {
            var items = Value.Split([';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            _options.SetList(Def.Key, IsEnabled ? items : []);
            return;
        }

        if (!IsEnabled)
        {
            _options.Unset(Def.Key);
            return;
        }

        var v = IsFlag ? string.Empty : Value.Trim();
        if (!IsFlag && OptionRules.ValidateValue(Def, v) is { } code)
        {
            // 无效值：保持界面输入，暂不写入；错误提示在 Sync 中刷新。
            ErrorText = Loc.F(code, Def.Switch, v);
            OnPropertyChanged(nameof(HasError));
            return;
        }

        _options.Set(Def.Key, v);
    }

    /// <summary>从参数集合刷新显示（参数被其他地方修改时调用）。</summary>
    public void Sync()
    {
        _syncing = true;
        try
        {
            if (IsList)
            {
                var list = _options.GetList(Def.Key);
                IsEnabled = list.Count > 0;
                var joined = string.Join("; ", list);
                var current = Value.Split([';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (!current.SequenceEqual(list, StringComparer.OrdinalIgnoreCase))
                {
                    Value = joined;
                }
            }
            else
            {
                var set = _options.IsSet(Def.Key);
                IsEnabled = set;
                if (set && !IsFlag)
                {
                    var v = _options.Get(Def.Key) ?? string.Empty;
                    if (!string.Equals(Value.Trim(), v, StringComparison.OrdinalIgnoreCase))
                    {
                        Value = v;
                    }
                }
            }

            var state = OptionRules.GetState(_options, Def.Key);
            IsLocked = state.Availability != OptionAvailability.Available && !_options.IsSet(Def.Key);
            StateText = state.Availability switch
            {
                OptionAvailability.Implied => Loc.F("Adv.ImpliedBy", "/" + state.Cause),
                OptionAvailability.Conflicted => Loc.F("Adv.ConflictsWith", "/" + state.Cause),
                _ => string.Empty,
            };
            if (state.Availability == OptionAvailability.Implied)
            {
                IsEnabled = true;
            }

            var err = !IsFlag && !IsList && IsEnabled && _options.IsSet(Def.Key)
                ? OptionRules.ValidateValue(Def, _options.Get(Def.Key) ?? string.Empty)
                : null;
            ErrorText = err is null ? string.Empty : Loc.F(err, Def.Switch, Value);
            OnPropertyChanged(nameof(HasState));
            OnPropertyChanged(nameof(HasError));
            OnPropertyChanged(nameof(IsModified));
        }
        finally
        {
            _syncing = false;
        }
    }

    public void RefreshTexts()
    {
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(CategoryName));
        OnPropertyChanged(nameof(ValuePlaceholder));
        Sync();
    }

    public bool Matches(string query) =>
        query.Length == 0
        || Def.Key.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Def.Syntax.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Description.Contains(query, StringComparison.CurrentCultureIgnoreCase);
}
