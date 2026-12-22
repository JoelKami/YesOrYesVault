using System.IO;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using YesOrYesVault.Core.Backup;

namespace YesOrYesVault.Desktop.Shared.Services;

/// <summary>Archivo elegido en el diálogo de abrir: nombre y contenido.</summary>
public sealed record PickedFile(string Name, byte[] Content);

/// <summary>
/// Diálogos de abrir y guardar archivos del sistema para los respaldos <c>.yoyv</c>.
/// Se conecta a la ventana principal al arrancar la app (ver App.axaml.cs).
/// </summary>
public sealed class FileDialogService
{
    /// <summary>Un respaldo más grande que esto no es razonable: se rechaza antes de leerlo completo.</summary>
    private const int MaxBackupBytes = 64 * 1024 * 1024;

    private static readonly FilePickerFileType BackupFileType = new("Respaldo de Yes or Yes Vault")
    {
        Patterns = ["*" + BackupFile.Extension]
    };

    private TopLevel? _topLevel;

    public void Attach(TopLevel topLevel) => _topLevel = topLevel;

    /// <summary>Pide dónde guardar el respaldo y lo escribe. Devuelve el nombre del archivo, o null si se canceló.</summary>
    public async Task<string?> SaveBackupAsync(string suggestedName, byte[] content)
    {
        if (_topLevel is null) return null;

        var file = await _topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Guardar respaldo",
            SuggestedFileName = suggestedName,
            DefaultExtension = BackupFile.Extension.TrimStart('.'),
            FileTypeChoices = [BackupFileType],
            ShowOverwritePrompt = true
        });
        if (file is null) return null;

        await using (var stream = await file.OpenWriteAsync())
        {
            stream.SetLength(0);
            await stream.WriteAsync(content);
        }

        return file.Name;
    }

    /// <summary>Pide un respaldo y lo lee completo. Null si se canceló.</summary>
    public async Task<PickedFile?> PickBackupAsync()
    {
        if (_topLevel is null) return null;

        var files = await _topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Abrir un respaldo",
            AllowMultiple = false,
            FileTypeFilter = [BackupFileType, FilePickerFileTypes.All]
        });
        if (files.Count == 0) return null;

        var file = files[0];
        var properties = await file.GetBasicPropertiesAsync();
        if (properties.Size is > MaxBackupBytes)
            throw new BackupException("El archivo es demasiado grande para ser un respaldo.");

        await using var stream = await file.OpenReadAsync();
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory);
        if (memory.Length > MaxBackupBytes)
            throw new BackupException("El archivo es demasiado grande para ser un respaldo.");

        return new PickedFile(file.Name, memory.ToArray());
    }
}
