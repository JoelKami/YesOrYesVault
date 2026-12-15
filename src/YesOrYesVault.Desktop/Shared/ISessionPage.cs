namespace YesOrYesVault.Desktop.Shared;

/// <summary>
/// Pantalla que tiene una sesión desbloqueada (llaves en memoria). Al cerrar la ventana,
/// el shell llama a <see cref="EndSession"/> para borrarlas igual que al cerrar sesión.
/// </summary>
public interface ISessionPage
{
    void EndSession();
}
