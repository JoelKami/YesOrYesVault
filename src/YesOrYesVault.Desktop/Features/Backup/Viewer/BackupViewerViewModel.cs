using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Core.Backup;
using YesOrYesVault.Core.Vault;
using YesOrYesVault.Desktop.Shared;
using YesOrYesVault.Desktop.Shared.Services;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Backup;
using YesOrYesVault.Infrastructure.Organizations;
using YesOrYesVault.Infrastructure.Vault;

namespace YesOrYesVault.Desktop.Features.Backup.Viewer;

/// <summary>
/// Visor de un respaldo <c>.yoyv</c> (solo lectura). Al abrirse hay 3 casos: tiene sobre para esta
/// cuenta (se abre directo), solo tiene contraseña (se pide) o ninguno (no se puede abrir).
/// Ya abierto, cada bóveda del respaldo se compara contra una bóveda actual y se pueden restaurar
/// credenciales elegidas, siempre como nuevas.
/// </summary>
public partial class BackupViewerViewModel : ViewModelBase, IDisposable
{
    private readonly BackupService _backups;
    private readonly VaultService _vaults;
    private readonly ClipboardService _clipboard;
    private readonly VaultSession _session;
    private readonly BackupPackage _package;
    private readonly OrgSummary? _currentOrg;
    private readonly IReadOnlyList<SharedVaultSummary> _currentOrgVaults;
    private readonly Action _onClose;

    private OpenedVault? _target;
    private IReadOnlyList<VaultCategory> _targetCategories = [];
    private IReadOnlyList<BackupComparisonItem> _comparison = [];
    private bool _disposed;

    /// <param name="currentOrg">Organización seleccionada en la barra lateral (destino de los respaldos de organización).</param>
    /// <param name="currentOrgVaults">Sus bóvedas compartidas a las que se tiene acceso.</param>
    public BackupViewerViewModel(
        BackupService backups, VaultService vaults, ClipboardService clipboard, VaultSession session,
        BackupPackage package, string fileName, OrgSummary? currentOrg, IReadOnlyList<SharedVaultSummary> currentOrgVaults,
        Action onClose)
    {
        _backups = backups;
        _vaults = vaults;
        _clipboard = clipboard;
        _session = session;
        _package = package;
        _currentOrg = currentOrg;
        _currentOrgVaults = currentOrgVaults;
        _onClose = onClose;

        FileName = fileName;
        UnlockPassword = "";
        RestoreText = "Restaurar como nuevas";
        SelectionText = "Marca las que quieras restaurar";
        Filters =
        [
            new BackupFilter(null, "Con diferencias"),
            new BackupFilter(BackupItemState.Changed, "Cambió"),
            new BackupFilter(BackupItemState.PossibleMatch, "Posible coincidencia"),
            new BackupFilter(BackupItemState.OnlyInBackup, "Solo en el respaldo"),
            new BackupFilter(BackupItemState.OnlyInVault, "Solo en la bóveda"),
            new BackupFilter(BackupItemState.Same, "Iguales")
        ];
        SelectedFilter = Filters[0];
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Encabezado (sale del encabezado visible del archivo, sin descifrar)
    // ═════════════════════════════════════════════════════════════════════════

    public string FileName { get; }

    /// <summary>"Mi bóveda · exportado el 22/12/2026" (+ "por otra cuenta" si aplica).</summary>
    public string MetaText
    {
        get
        {
            var header = _package.Header;
            string scope = _package.IsOrganization ? (OrganizationName ?? "Bóvedas de organización") : "Mi bóveda";
            string who = header.ExportedBy == _session.Uid ? "" : " por otra cuenta";
            return $"{scope} · exportado el {header.CreatedAt.ToLocalTime():dd/MM/yyyy}{who}";
        }
    }

    /// <summary>Protecciones que trae el archivo.</summary>
    public string ProtectionText => _package.HasPassword ? "Cuenta · Contraseña" : "Solo cuenta";

    /// <summary>Con qué se abrió ("Abierto con tu cuenta" / "Abierto con contraseña"); null mientras no se abre.</summary>
    [ObservableProperty]
    public partial string? OpenedWithText { get; set; }

    /// <summary>Encabezado de la columna del respaldo en la tabla.</summary>
    public string BackupColumnTitle => $"En el respaldo · {_package.Header.CreatedAt.ToLocalTime():dd/MM/yyyy}";

    // ═════════════════════════════════════════════════════════════════════════
    // Abrir: 3 casos
    // ═════════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAskingPassword), nameof(IsUnavailable), nameof(IsOpened))]
    public partial BackupViewerStage Stage { get; set; }

    public bool IsAskingPassword => Stage == BackupViewerStage.AskingPassword;

    public bool IsUnavailable => Stage == BackupViewerStage.Unavailable;

    public bool IsOpened => Stage == BackupViewerStage.Opened;

    /// <summary>Por qué no sirve la protección por cuenta (otra cuenta u otra organización).</summary>
    public string AccountUnavailableText => _package.IsOrganization
        ? "La protección por cuenta no está disponible: esta cuenta no era administradora de esa organización cuando se exportó (o la organización es otra)."
        : "La protección por cuenta no está disponible: este respaldo se exportó con otra cuenta.";

    public Task LoadAsync() => RunAsync(async () =>
    {
        switch (_backups.GetUnlockMode(_package, _session))
        {
            case BackupUnlockMode.Account:
                BackupContent content;
                try
                {
                    content = await _backups.OpenWithAccountAsync(_package, _session);
                }
                catch (BackupException) when (_package.HasPassword)
                {
                    // El sobre de la cuenta no abrió (p. ej. llaves nuevas): queda la contraseña
                    Stage = BackupViewerStage.AskingPassword;
                    throw;
                }
                OpenedWithText = "Abierto con tu cuenta";
                ShowContent(content);
                await CompareAsync();
                break;
            case BackupUnlockMode.Password:
                Stage = BackupViewerStage.AskingPassword;
                break;
            default:
                Stage = BackupViewerStage.Unavailable;
                break;
        }
    }, busyMessage: "Abriendo el respaldo…");

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand))]
    public partial string UnlockPassword { get; set; }

    private bool CanUnlock() => UnlockPassword.Length > 0;

    [RelayCommand(CanExecute = nameof(CanUnlock))]
    private Task UnlockAsync() => RunAsync(async () =>
    {
        var content = await _backups.OpenWithPasswordAsync(_package, UnlockPassword);
        UnlockPassword = "";
        OpenedWithText = "Abierto con contraseña";
        ShowContent(content);
        await CompareAsync();
    }, busyMessage: "Comprobando la contraseña… tarda unos segundos.");

    // ═════════════════════════════════════════════════════════════════════════
    // Bóveda del respaldo y bóveda con la que se compara
    // ═════════════════════════════════════════════════════════════════════════

    public ObservableCollection<BackupVault> BackupVaults { get; } = [];

    public bool HasSeveralBackupVaults => BackupVaults.Count > 1;

    /// <summary>Nombre de la organización del respaldo (va cifrado: se conoce al abrirlo).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MetaText))]
    public partial string? OrganizationName { get; set; }

    [ObservableProperty]
    public partial BackupVault? SelectedBackupVault { get; set; }

    public ObservableCollection<RestoreTarget> Targets { get; } = [];

    public bool HasTargets => Targets.Count > 0;

    [ObservableProperty]
    public partial RestoreTarget? SelectedTarget { get; set; }

    /// <summary>Aviso cuando no hay con qué comparar o el destino es otra organización.</summary>
    [ObservableProperty]
    public partial string? TargetNotice { get; set; }

    private bool _suppressTargetChange;

    private void ShowContent(BackupContent content)
    {
        BackupVaults.Clear();
        foreach (var vault in content.Vaults) BackupVaults.Add(vault);
        OnPropertyChanged(nameof(HasSeveralBackupVaults));

        OrganizationName = content.Organization?.Name;

        _suppressTargetChange = true;
        BuildTargets();
        SelectedBackupVault = BackupVaults.FirstOrDefault();
        SelectedTarget = DefaultTargetFor(SelectedBackupVault);
        _suppressTargetChange = false;

        Stage = BackupViewerStage.Opened;
    }

    /// <summary>
    /// Respaldos personales: la bóveda personal o las compartidas de la organización seleccionada.
    /// Respaldos de organización: solo las compartidas de la organización seleccionada.
    /// </summary>
    private void BuildTargets()
    {
        Targets.Clear();
        if (!_package.IsOrganization) Targets.Add(new RestoreTarget("Mi bóveda", "Personal", null));

        foreach (var vault in _currentOrgVaults)
            Targets.Add(new RestoreTarget(vault.Name, _currentOrg?.Name ?? "Compartida", vault));

        OnPropertyChanged(nameof(HasTargets));

        if (Targets.Count == 0)
            TargetNotice = "No hay una bóveda compartida para comparar: selecciona en la barra lateral una organización con bóvedas. Mientras, se muestra solo el contenido del respaldo.";
        else if (_package.IsOrganization && _package.Header.Scope.OrgId != _currentOrg?.Id)
            TargetNotice = $"Este respaldo es de otra organización: se compara con las bóvedas de “{_currentOrg?.Name}”.";
        else
            TargetNotice = null;
    }

    /// <summary>Misma bóveda por id; si no, por nombre; si no, la primera.</summary>
    private RestoreTarget? DefaultTargetFor(BackupVault? vault)
    {
        if (vault is null || Targets.Count == 0) return null;
        if (!_package.IsOrganization) return Targets[0];

        return Targets.FirstOrDefault(t => t.Shared?.Id == vault.Id)
               ?? Targets.FirstOrDefault(t => t.Shared?.Name == vault.Name)
               ?? Targets[0];
    }

    partial void OnSelectedBackupVaultChanged(BackupVault? value)
    {
        if (_suppressTargetChange || value is null) return;

        _suppressTargetChange = true;
        var target = DefaultTargetFor(value);
        bool sameTarget = target == SelectedTarget;
        SelectedTarget = target;
        _suppressTargetChange = false;

        // Si el destino no cambió, la bóveda abierta sirve: solo se vuelve a comparar
        _ = RunAsync(sameTarget ? (Func<Task>)RecompareAsync : CompareAsync, busyMessage: "Comparando…");
    }

    partial void OnSelectedTargetChanged(RestoreTarget? value)
    {
        if (!_suppressTargetChange) _ = RunAsync(CompareAsync, busyMessage: "Comparando…");
    }

    /// <summary>Abre la bóveda destino (la anterior se cierra y su clave se borra) y compara.</summary>
    private async Task CompareAsync()
    {
        _target?.Dispose();
        _target = null;
        _targetCategories = [];

        if (SelectedTarget is { } target)
        {
            _target = target.Shared is { } shared && _currentOrg is { } org
                ? await _vaults.OpenSharedVaultAsync(_session, org.Id, shared.Id)
                : await _vaults.OpenPersonalVaultAsync(_session);
        }

        await RecompareAsync();
    }

    private async Task RecompareAsync()
    {
        if (SelectedBackupVault is not { } backup) return;

        IReadOnlyList<VaultCredential> current = [];
        if (_target is not null)
        {
            _targetCategories = await _target.GetCategoriesAsync();
            current = await _target.GetCredentialsAsync();
        }

        _comparison = BackupComparer.Compare(backup, current, _targetCategories);
        RebuildRows();
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Lista y filtros
    // ═════════════════════════════════════════════════════════════════════════

    public IReadOnlyList<BackupFilter> Filters { get; }

    [ObservableProperty]
    public partial BackupFilter? SelectedFilter { get; set; }

    partial void OnSelectedFilterChanged(BackupFilter? value) => ApplyFilter();

    private readonly List<BackupItemRow> _allRows = [];

    public ObservableCollection<BackupItemRow> Rows { get; } = [];

    public bool HasNoRows => IsOpened && Rows.Count == 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial BackupItemRow? SelectedRow { get; set; }

    public bool HasSelection => SelectedRow is not null;

    private void RebuildRows()
    {
        string? selectedKey = SelectedRow?.Key;
        foreach (var row in _allRows) row.PropertyChanged -= OnRowChanged;
        _allRows.Clear();

        foreach (var item in _comparison)
        {
            var row = new BackupItemRow(item, canRestore: _target is not null);
            row.PropertyChanged += OnRowChanged;
            _allRows.Add(row);
        }

        foreach (var filter in Filters)
            filter.Count = _allRows.Count(r => filter.Matches(r.Item.State));

        ApplyFilter();
        SelectedRow = Rows.FirstOrDefault(r => r.Key == selectedKey) ?? Rows.FirstOrDefault();
        UpdateRestoreState();
    }

    private void ApplyFilter()
    {
        var selected = SelectedRow;
        Rows.Clear();
        foreach (var row in _allRows.Where(r => SelectedFilter?.Matches(r.Item.State) ?? true))
            Rows.Add(row);

        SelectedRow = selected is not null && Rows.Contains(selected) ? selected : Rows.FirstOrDefault();
        OnPropertyChanged(nameof(HasNoRows));
    }

    private void OnRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BackupItemRow.IsChecked)) UpdateRestoreState();
    }

    // ═════════════════════════════════════════════════════════════════════════
    // Detalle: respaldo vs. ahora
    // ═════════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordToggleText))]
    public partial bool ShowPasswords { get; set; }

    public string PasswordToggleText => ShowPasswords ? "Ocultar contraseñas" : "Mostrar contraseñas";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HistoryToggleText))]
    public partial bool ShowHistory { get; set; }

    public string HistoryToggleText => ShowHistory ? "Ocultar" : "Ver";

    public IReadOnlyList<CompareRow> DetailRows => SelectedRow is { } row ? BuildDetail(row.Item) : [];

    public bool HasCurrentColumn => SelectedRow?.Item.Current is not null;

    public bool HasBackupCopy => SelectedRow?.Item.Backup is not null;

    /// <summary>
    /// Versiones anteriores que trae el respaldo (las que tenía la credencial al exportar). Sirve para
    /// recuperar, por ejemplo, una contraseña de antes que ya no está en ningún lado.
    /// </summary>
    public IReadOnlyList<HistoryRow> BackupHistory =>
        SelectedRow?.Item.Backup is { } b
            ? b.History.Select((v, i) =>
            {
                // La versión siguiente (más nueva) es la anterior en la lista, o la actual del respaldo
                string newerPassword = i == 0 ? b.Password : b.History[i - 1].Password;
                string detail = string.Join(" · ", new[] { v.Username, v.Url }.Where(x => x.Length > 0));
                return new HistoryRow(
                    v.SavedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
                    detail.Length == 0 ? v.Title : detail,
                    v.Password,
                    passwordChanged: v.Password != newerPassword,
                    showPassword: ShowPasswords,
                    copy: text => _clipboard.CopySensitiveAsync(text));
            }).ToList()
            : [];

    public string HistoryCountText => SelectedRow?.Item.Backup?.History.Count switch
    {
        null or 0 => "",
        1 => "1 versión anterior",
        { } n => $"{n} versiones anteriores"
    };

    public bool HasBackupHistory => SelectedRow?.Item.Backup?.History.Count > 0;

    public bool IsHistoryVisible => ShowHistory && HasBackupHistory;

    /// <summary>Si la contraseña del respaldo está en el historial actual, hasta cuándo sirvió.</summary>
    public string? HistoryNotice => SelectedRow?.Item.BackupPasswordValidUntil is { } until
        ? $"La contraseña del respaldo está en el historial actual: estuvo vigente hasta el {until.ToLocalTime():dd/MM/yyyy HH:mm}. Se cambió después de este respaldo."
        : null;

    public bool HasHistoryNotice => HistoryNotice is not null;

    partial void OnSelectedRowChanged(BackupItemRow? value) => NotifyDetail();

    partial void OnShowPasswordsChanged(bool value) => NotifyDetail();

    partial void OnShowHistoryChanged(bool value) => OnPropertyChanged(nameof(IsHistoryVisible));

    private void NotifyDetail()
    {
        OnPropertyChanged(nameof(DetailRows));
        OnPropertyChanged(nameof(HasCurrentColumn));
        OnPropertyChanged(nameof(HasBackupCopy));
        OnPropertyChanged(nameof(BackupHistory));
        OnPropertyChanged(nameof(HasBackupHistory));
        OnPropertyChanged(nameof(HistoryCountText));
        OnPropertyChanged(nameof(IsHistoryVisible));
        OnPropertyChanged(nameof(HistoryNotice));
        OnPropertyChanged(nameof(HasHistoryNotice));
    }

    private IReadOnlyList<CompareRow> BuildDetail(BackupComparisonItem item)
    {
        var b = item.Backup;
        var c = item.Current;
        var changed = item.ChangedFields.ToHashSet();

        string? BackupCategory() =>
            b?.CategoryId is { } id ? SelectedBackupVault?.Categories.FirstOrDefault(x => x.Id == id)?.Name : null;
        string? CurrentCategory() =>
            c?.CategoryId is { } id ? _targetCategories.FirstOrDefault(x => x.Id == id)?.Name : null;
        string? Secret(string? value) => value is null ? null : ShowPasswords ? value : Mask(value);

        return
        [
            new("Nombre", b?.Title, c?.Data.Title, changed.Contains("Nombre")),
            new("Usuario", b?.Username, c?.Data.Username, changed.Contains("Usuario")),
            new("Contraseña", Secret(b?.Password), Secret(c?.Data.Password), changed.Contains("Contraseña")),
            new("Sitio web", b?.Url, c?.Data.Url, changed.Contains("Sitio web")),
            new("Notas", b?.Notes, c?.Data.Notes, changed.Contains("Notas")),
            new("Categoría", b is null ? null : BackupCategory() ?? "Sin categoría",
                c is null ? null : CurrentCategory() ?? "Sin categoría", changed.Contains("Categoría")),
            new("Modificada", b?.UpdatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm"),
                c?.UpdatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm"), false)
        ];
    }

    private static string Mask(string value) => value.Length == 0 ? "" : "••••••••••";

    [RelayCommand]
    private void ToggleShowPasswords() => ShowPasswords = !ShowPasswords;

    [RelayCommand]
    private void ToggleHistory() => ShowHistory = !ShowHistory;

    /// <summary>Copia rápida, sin aviso (como en la lista de la bóveda); se borra del portapapeles en 30 s.</summary>
    [RelayCommand]
    private Task CopyBackupPasswordAsync() =>
        SelectedRow?.Item.Backup is { } b ? _clipboard.CopySensitiveAsync(b.Password) : Task.CompletedTask;

    // ═════════════════════════════════════════════════════════════════════════
    // Restaurar
    // ═════════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial int CheckedCount { get; set; }

    [ObservableProperty]
    public partial string RestoreText { get; set; }

    /// <summary>"2 seleccionadas"; si no hay ninguna, cómo se seleccionan.</summary>
    [ObservableProperty]
    public partial string SelectionText { get; set; }

    private void UpdateRestoreState()
    {
        CheckedCount = _allRows.Count(r => r.IsChecked);
        SelectionText = CheckedCount switch
        {
            0 => "Marca las que quieras restaurar",
            1 => "1 seleccionada",
            _ => $"{CheckedCount} seleccionadas"
        };
        RestoreText = CheckedCount == 0 ? "Restaurar como nuevas" : $"Restaurar como nuevas ({CheckedCount})";
        RestoreCommand.NotifyCanExecuteChanged();
    }

    private bool CanRestore() => CheckedCount > 0 && _target is not null;

    /// <summary>
    /// Crea las marcadas en la bóveda destino como credenciales nuevas, con su historial.
    /// Nunca escribe encima de otra: si ya existía, quedan las dos.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRestore))]
    private Task RestoreAsync() => RunAsync(async () =>
    {
        if (_target is null || SelectedBackupVault is not { } backup) return;

        var selected = _allRows.Where(r => r.IsChecked && r.Item.Backup is not null).Select(r => r.Item.Backup!).ToList();
        var restored = await _backups.RestoreAsync(_target, backup, selected);
        await RecompareAsync();

        string what = restored.Count == 1 ? "1 credencial restaurada" : $"{restored.Count} credenciales restauradas";
        InfoMessage = $"{what} en “{SelectedTarget?.Label}” como nuevas.";
    }, busyMessage: "Restaurando…");

    [RelayCommand]
    private void Close() => _onClose();

    /// <summary>Cierra la bóveda destino (su clave se borra) y suelta el contenido descifrado.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _target?.Dispose();
        _target = null;
        foreach (var row in _allRows) row.PropertyChanged -= OnRowChanged;
        _allRows.Clear();
        Rows.Clear();
        BackupVaults.Clear();
        _comparison = [];
        UnlockPassword = "";
    }
}

public enum BackupViewerStage
{
    Loading,
    AskingPassword,
    Unavailable,
    Opened
}

/// <summary>Bóveda donde se compara y restaura. <see cref="Shared"/> null = la bóveda personal.</summary>
public sealed record RestoreTarget(string Label, string Subtitle, SharedVaultSummary? Shared)
{
    public override string ToString() => Label;
}

/// <summary>Chip de filtro con su conteo.</summary>
public partial class BackupFilter : ObservableObject
{
    public BackupFilter(BackupItemState? state, string label)
    {
        State = state;
        Label = label;
    }

    /// <summary>Null = todas las que tienen alguna diferencia (todo menos "Igual").</summary>
    public BackupItemState? State { get; }

    public string Label { get; }

    public bool Matches(BackupItemState state) => State is { } s ? state == s : state != BackupItemState.Same;

    // Clases de estilo: cada chip lleva el color de su estado
    public bool IsChanged => State == BackupItemState.Changed;
    public bool IsPossibleMatch => State == BackupItemState.PossibleMatch;
    public bool IsOnlyInBackup => State == BackupItemState.OnlyInBackup;
    public bool IsOnlyInVault => State == BackupItemState.OnlyInVault;
    public bool IsSame => State == BackupItemState.Same;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text))]
    public partial int Count { get; set; }

    public string Text => $"{Label} · {Count}";
}

/// <summary>Fila de la lista de comparación.</summary>
public partial class BackupItemRow : ObservableObject
{
    public BackupItemRow(BackupComparisonItem item, bool canRestore)
    {
        Item = item;

        // Restaurar solo tiene sentido si hay copia en el respaldo y algo distinto de lo actual
        CanRestore = canRestore && item.Backup is not null && item.State != BackupItemState.Same;
    }

    public BackupComparisonItem Item { get; }

    /// <summary>Para conservar la selección al volver a comparar.</summary>
    public string Key => Item.Backup?.Id ?? "vault:" + Item.Current?.Id;

    public string Title => Item.Backup?.Title ?? Item.Current?.Data.Title ?? "";

    /// <summary>Qué pasó con ella, en palabras (el usuario se ve en el detalle).</summary>
    public string Subtitle => Item.State switch
    {
        BackupItemState.Changed => DescribeChanges(Item.ChangedFields),
        BackupItemState.PossibleMatch => Item.ChangedFields.Count == 0
            ? "Mismo nombre y sitio web, con otro id"
            : $"Mismo nombre y sitio web · {DescribeChanges(Item.ChangedFields).ToLowerInvariant()}",
        BackupItemState.OnlyInBackup => "Ya no está en la bóveda",
        BackupItemState.OnlyInVault => "Se creó después del respaldo",
        _ => "Sin cambios"
    };

    public string StateLabel => Item.State switch
    {
        BackupItemState.Changed => "Cambió",
        BackupItemState.PossibleMatch => "Posible",
        BackupItemState.OnlyInBackup => "Solo en respaldo",
        BackupItemState.OnlyInVault => "Solo en bóveda",
        _ => "Igual"
    };

    private static readonly HashSet<string> FeminineFields = ["Contraseña", "Notas", "Categoría"];

    /// <summary>
    /// "Contraseña distinta", "Notas distintas", "Usuario y sitio web distintos",
    /// "Contraseña, usuario y notas distintos".
    /// </summary>
    private static string DescribeChanges(IReadOnlyList<string> fields)
    {
        if (fields.Count == 0) return "Sin cambios";

        if (fields.Count == 1)
        {
            string field = fields[0];
            string ending = field switch
            {
                "Notas" => "distintas",
                _ when FeminineFields.Contains(field) => "distinta",
                _ => "distinto"
            };
            return $"{field} {ending}";
        }

        var names = fields.Select((f, i) => i == 0 ? f : f.ToLowerInvariant()).ToList();
        string list = string.Join(", ", names.Take(names.Count - 1)) + " y " + names[^1];
        string plural = fields.All(FeminineFields.Contains) ? "distintas" : "distintos";
        return $"{list} {plural}";
    }

    /// <summary>Clase de estilo de la etiqueta de estado.</summary>
    public bool IsChanged => Item.State == BackupItemState.Changed;
    public bool IsPossibleMatch => Item.State == BackupItemState.PossibleMatch;
    public bool IsOnlyInBackup => Item.State == BackupItemState.OnlyInBackup;
    public bool IsOnlyInVault => Item.State == BackupItemState.OnlyInVault;
    public bool IsSame => Item.State == BackupItemState.Same;

    public bool CanRestore { get; }

    [ObservableProperty]
    public partial bool IsChecked { get; set; }
}

/// <summary>Fila de la tabla del detalle. Un valor null = esa columna no tiene la credencial.</summary>
public sealed record CompareRow(string Label, string? BackupValue, string? CurrentValue, bool IsChanged)
{
    public string BackupText => BackupValue is null ? "—" : BackupValue.Length == 0 ? "(vacío)" : BackupValue;

    public string CurrentText => CurrentValue is null ? "—" : CurrentValue.Length == 0 ? "(vacío)" : CurrentValue;
}

/// <summary>Versión anterior guardada en el respaldo, con su contraseña (si era distinta) para copiarla.</summary>
public partial class HistoryRow
{
    private readonly string _password;
    private readonly Func<string, Task> _copy;

    public HistoryRow(string date, string detail, string password, bool passwordChanged, bool showPassword, Func<string, Task> copy)
    {
        Date = date;
        Detail = detail;
        _password = password;
        PasswordChanged = passwordChanged && password.Length > 0;
        PasswordText = showPassword ? password : "••••••••••";
        _copy = copy;
    }

    public string Date { get; }

    public string Detail { get; }

    /// <summary>La contraseña solo se muestra si esa versión tenía otra distinta.</summary>
    public bool PasswordChanged { get; }

    public string PasswordText { get; }

    public string ChangedText => PasswordChanged ? "otra contraseña" : "";

    [RelayCommand]
    private Task CopyPassword() => _copy(_password);
}