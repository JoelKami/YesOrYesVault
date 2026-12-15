# YesOrYesVault

Un gestor de contraseñas para Windows con una regla muy simple: **para abrirlo, la contraseña y la huella tienen que decir que sí.**

Todo se cifra en tu equipo antes de subirse. En la nube (Firebase) solo hay datos cifrados que, sin tus llaves, no sirven para nada. Ni siquiera quien administra el proyecto puede ver qué guardas.

## Lo que puedes hacer

- **Guardar tus credenciales** en tu bóveda personal, con categorías y búsqueda. Lo que copias se borra solo del portapapeles a los 30 segundos y no queda en el historial de Win+V.
- **Generar contraseñas** a tu gusto, de 8 a 64 caracteres. Un medidor te dice qué tan fuertes son, desde "Débil" hasta "Irrompible" (a partir de unos 50 caracteres variados).
- **Volver a una versión anterior** de una credencial: se guardan las últimas 10. Si una contraseña vieja se filtró, también puedes borrar el historial.
- **Compartir con tu equipo, tu familia o quien quieras** usando organizaciones. Creas una, generas un código de invitación y la otra persona entra con él. Tú decides a qué bóvedas tiene acceso cada quien.
- **Usarlo en varias PCs.** Cada equipo registra su propia huella, y si algún día pierdes uno, entras con tu código de recuperación.

## Cómo funciona por dentro (versión corta)

1. Tu **contraseña maestra** pasa por Argon2id y se convierte en dos llaves: una para iniciar sesión y otra para cifrar. La contraseña nunca sale de tu PC.
2. Tu **huella** activa una llave guardada en el chip de seguridad (TPM) de tu equipo. Esa llave, combinada con la de cifrado, abre tu llave privada.
3. Tu **llave privada** (RSA-3072) abre la clave de cada bóveda, y cada bóveda cifra su contenido con AES-256-GCM.
4. Cuando **compartes una bóveda**, su clave se sella con la llave pública de la otra persona. Cuando **quitas a alguien**, la bóveda cambia de clave y todo se vuelve a cifrar.

Encima de todo eso están las reglas de Firestore, que deciden quién puede tocar qué. El cifrado protege lo que guardas y las reglas protegen la estructura.

## Lo que conviene saber

> [!WARNING]
> **Si olvidas la contraseña y también pierdes el código de recuperación, no hay vuelta atrás.** Nadie, ni yo, puede abrir tu bóveda. Guarda el código en papel.
- Todavía no hay forma de exportar la bóveda. Ya está en la lista.

## Para usarlo

Necesitas Windows 10 u 11 con **Windows Hello** configurado (huella o PIN) e internet.

1. Descarga `YesOrYesVault...exe` de la [última versión](../../releases/latest).
2. Ábrelo. No hay instalador.

Como el `.exe` aún no está firmado, Chrome y Windows te van a advertir la primera vez. En Chrome dale *Conservar*; en la ventana azul de Windows, *Más información → Ejecutar de todas formas*.

## Si prefieres compilarlo tú

Con el SDK de .NET 10:

```bash
git clone https://github.com/JoelKami/YesOrYesVault.git
cd YesOrYesVault
dotnet test
dotnet run --project src/YesOrYesVault.Desktop
```

Para sacar el `.exe` portable a dist/:

```bash
dotnet publish src/YesOrYesVault.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o dist
```

## De qué está hecho

C# y .NET 10, Avalonia para la interfaz, Windows Hello para la huella y Firebase (por REST) para guardar todo cifrado. El código está en tres capas: `Core` (criptografía), `Infrastructure` (Firebase, Hello, cuentas) y `Desktop` (la app).
