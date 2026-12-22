using System.Security.Cryptography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YesOrYesVault.Core.Backup;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Firebase;
using YesOrYesVault.Infrastructure.Firestore;
using YesOrYesVault.Infrastructure.Hardware;

namespace YesOrYesVault.Desktop.Shared;

/// <summary>
/// Base de todas las pantallas: estado de carga y mensajes de información/error,
/// que se muestran con el control compartido <c>StatusPanel</c>.
/// </summary>
public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? InfoMessage { get; set; }

    /// <summary>Cierra los avisos (botón ✕ del <c>StatusPanel</c>).</summary>
    [RelayCommand]
    private void DismissMessages()
    {
        InfoMessage = null;
        ErrorMessage = null;
    }

    /// <summary>
    /// Ejecuta una acción con la barra de progreso activa. Cualquier excepción se convierte
    /// en un mensaje legible en <see cref="ErrorMessage"/>.
    /// </summary>
    protected async Task RunAsync(Func<Task> action, string? busyMessage = null)
    {
        ErrorMessage = null;
        InfoMessage = busyMessage;
        IsBusy = true;
        try
        {
            await action();

            // El mensaje de "cargando…" se quita al terminar; uno nuevo puesto por la acción se conserva
            if (InfoMessage == busyMessage) InfoMessage = null;
        }
        catch (Exception e)
        {
            InfoMessage = null;
            ErrorMessage = ToUserMessage(e);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string ToUserMessage(Exception e) => e switch
    {
        AccountException or FirebaseAuthException or FirestoreException or HardwareKeyException or BackupException => e.Message,
        HttpRequestException => "No hay conexión con el servidor. Revisa tu internet.",
        TaskCanceledException => "El servidor tardó demasiado en responder. Inténtalo de nuevo.",
        CryptographicException => "Error criptográfico al abrir los datos.",
        _ => $"Error inesperado: {e.Message}"
    };
}
