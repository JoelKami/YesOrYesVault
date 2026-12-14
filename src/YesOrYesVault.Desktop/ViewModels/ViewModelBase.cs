using System.Net.Http;
using System.Security.Cryptography;
using CommunityToolkit.Mvvm.ComponentModel;
using YesOrYesVault.Infrastructure.Account;
using YesOrYesVault.Infrastructure.Firebase;
using YesOrYesVault.Infrastructure.Firestore;
using YesOrYesVault.Infrastructure.Hardware;

namespace YesOrYesVault.Desktop.ViewModels;

public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string? InfoMessage { get; set; }

    /// <summary>
    /// Ejecuta una acción mostrando la barra de progreso y convirtiendo cualquier
    /// excepción en un mensaje legible en <see cref="ErrorMessage"/>.
    /// </summary>
    protected async Task RunAsync(Func<Task> action, string? busyMessage = null)
    {
        ErrorMessage = null;
        InfoMessage = busyMessage;
        IsBusy = true;
        try
        {
            await action();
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
        AccountException or FirebaseAuthException or FirestoreException or HardwareKeyException => e.Message,
        HttpRequestException => "No hay conexión con el servidor. Revisa tu internet.",
        TaskCanceledException => "El servidor tardó demasiado en responder. Inténtalo de nuevo.",
        CryptographicException => "Error criptográfico al abrir tus datos.",
        _ => $"Error inesperado: {e.Message}"
    };
}
