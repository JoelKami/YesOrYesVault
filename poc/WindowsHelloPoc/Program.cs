// ─────────────────────────────────────────────────────────────────────────────
// POC: Windows Hello como segundo factor criptográfico para YesOrYesVault
//
// Qué valida:
//   1. Que Windows Hello crea una llave en el TPM y firma con tu huella.
//   2. Que la firma del MISMO reto sale IDÉNTICA cada vez (determinista).
//   3. Qué esquema de firma usa (PKCS#1 v1.5 o PSS) verificando con la pública.
//   4. Que de esa firma sale una KEK estable ENTRE EJECUCIONES:
//        - 1a ejecución: cifra un mensaje y lo guarda.
//        - 2a ejecución: lo descifra (misma contraseña + misma huella).
//        - Con contraseña incorrecta debe FALLAR.
//
// Uso:
//   dotnet run            → prueba normal
//   dotnet run -- --borrar → borra la llave del TPM y los archivos del POC
// ─────────────────────────────────────────────────────────────────────────────

using System.Security.Cryptography;
using System.Text;
using Windows.Security.Credentials;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.Core;
using Windows.Storage.Streams;

const string KeyName = "YesOrYesVault_POC";
var dataDir = Path.Combine(AppContext.BaseDirectory, "poc-data");
var retoPath = Path.Combine(dataDir, "reto.bin");
var cifradoPath = Path.Combine(dataDir, "cifrado.bin");

Console.OutputEncoding = Encoding.UTF8;
Console.WriteLine("════════ POC Windows Hello · YesOrYesVault ════════\n");

// ─── Modo borrar ─────────────────────────────────────────────────────────────
if (args.Contains("--borrar"))
{
    await KeyCredentialManager.DeleteAsync(KeyName);
    if (Directory.Exists(dataDir)) Directory.Delete(dataDir, recursive: true);
    Console.WriteLine("Llave del TPM y archivos del POC borrados.");
    return;
}

// ─── 0. ¿Hay Windows Hello? ──────────────────────────────────────────────────
if (!await KeyCredentialManager.IsSupportedAsync())
{
    Console.WriteLine("❌ Windows Hello no está configurado en este equipo.");
    Console.WriteLine("   Configúralo en Configuración → Cuentas → Opciones de inicio de sesión.");
    return;
}
Console.WriteLine("✅ Windows Hello disponible.");

// ─── 1. Abrir o crear la llave en el TPM ─────────────────────────────────────
KeyCredential credential;
var abierta = await KeyCredentialManager.OpenAsync(KeyName);
if (abierta.Status == KeyCredentialStatus.Success)
{
    credential = abierta.Credential;
    Console.WriteLine("✅ Llave existente encontrada en el TPM.");
}
else
{
    Console.WriteLine("🔑 Creando llave nueva en el TPM. Windows te pedirá la huella...");
    Console.WriteLine("   (Si no ves la ventana, búscala en la barra de tareas: a veces sale detrás de la consola)");
    var creada = await KeyCredentialManager.RequestCreateAsync(KeyName, KeyCredentialCreationOption.FailIfExists);
    if (creada.Status != KeyCredentialStatus.Success)
    {
        Console.WriteLine($"❌ No se pudo crear la llave: {creada.Status}");
        return;
    }
    credential = creada.Credential;
    Console.WriteLine("✅ Llave creada.");
}

// Llave pública (no requiere huella)
byte[] publicKeyDer = ToBytes(credential.RetrievePublicKey(CryptographicPublicKeyBlobType.X509SubjectPublicKeyInfo));
using var rsaPublica = RSA.Create();
rsaPublica.ImportSubjectPublicKeyInfo(publicKeyDer, out _);
Console.WriteLine($"   Algoritmo: RSA-{rsaPublica.KeySize}");

// ─── 2. Reto fijo para este equipo ───────────────────────────────────────────
Directory.CreateDirectory(dataDir);
byte[] reto;
if (File.Exists(retoPath))
{
    reto = await File.ReadAllBytesAsync(retoPath);
}
else
{
    reto = RandomNumberGenerator.GetBytes(32);
    await File.WriteAllBytesAsync(retoPath, reto);
}

// ─── 3. Firmar dos veces y comparar ──────────────────────────────────────────
Console.WriteLine("\n✍️  Firma #1: pon tu huella...");
byte[] firma1 = await Firmar(credential, reto);
Console.WriteLine("✍️  Firma #2: pon tu huella otra vez...");
byte[] firma2 = await Firmar(credential, reto);

bool determinista = CryptographicOperations.FixedTimeEquals(firma1, firma2);
Console.WriteLine($"\n   Huella de firma #1: {Huella(firma1)}");
Console.WriteLine($"   Huella de firma #2: {Huella(firma2)}");
Console.WriteLine(determinista
    ? "✅ DETERMINISTA: ambas firmas son idénticas."
    : "❌ NO determinista: las firmas difieren. El diseño necesita otro enfoque.");

// ─── 4. ¿Qué esquema de firma usa? ───────────────────────────────────────────
bool esPkcs1 = rsaPublica.VerifyData(reto, firma1, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
bool esPss = rsaPublica.VerifyData(reto, firma1, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
Console.WriteLine($"   Verifica como RSA-PKCS#1 v1.5 + SHA-256: {(esPkcs1 ? "sí" : "no")}");
Console.WriteLine($"   Verifica como RSA-PSS + SHA-256:         {(esPss ? "sí" : "no")}");

CryptographicOperations.ZeroMemory(firma2);
if (!determinista)
{
    CryptographicOperations.ZeroMemory(firma1);
    return;
}

// ─── 5. Derivar secreto_chip y KEK ───────────────────────────────────────────
byte[] secretoChip = HKDF.DeriveKey(
    HashAlgorithmName.SHA256, ikm: firma1, outputLength: 32,
    salt: reto, info: Encoding.UTF8.GetBytes("YesOrYesVault/secreto_chip/v1"));
CryptographicOperations.ZeroMemory(firma1);

Console.Write("\n🔒 Escribe una contraseña de prueba: ");
string password = LeerOculto();

// SOLO PARA EL POC: en la app real la clave maestra sale de Argon2id, no de SHA-256.
byte[] claveMaestra = SHA256.HashData(Encoding.UTF8.GetBytes(password));

byte[] kek = HKDF.DeriveKey(
    HashAlgorithmName.SHA256, ikm: [.. claveMaestra, .. secretoChip], outputLength: 32,
    info: Encoding.UTF8.GetBytes("YesOrYesVault/kek/v1"));
CryptographicOperations.ZeroMemory(claveMaestra);
CryptographicOperations.ZeroMemory(secretoChip);

// ─── 6. Cifrar (1a vez) o descifrar (siguientes) ─────────────────────────────
using var aes = new AesGcm(kek, tagSizeInBytes: 16);
CryptographicOperations.ZeroMemory(kek);

if (!File.Exists(cifradoPath))
{
    const string mensaje = "Si lees esto, la KEK es estable entre ejecuciones 🎉";
    byte[] nonce = RandomNumberGenerator.GetBytes(12);
    byte[] plano = Encoding.UTF8.GetBytes(mensaje);
    byte[] cifrado = new byte[plano.Length];
    byte[] tag = new byte[16];
    aes.Encrypt(nonce, plano, cifrado, tag);

    await File.WriteAllBytesAsync(cifradoPath, [.. nonce, .. tag, .. cifrado]);
    Console.WriteLine("\n✅ Mensaje cifrado y guardado.");
    Console.WriteLine("👉 Ahora cierra y vuelve a ejecutar `dotnet run` con la MISMA contraseña.");
    Console.WriteLine("   Después pruébalo con una contraseña DISTINTA: debe fallar.");
}
else
{
    byte[] datos = await File.ReadAllBytesAsync(cifradoPath);
    byte[] nonce = datos[..12];
    byte[] tag = datos[12..28];
    byte[] cifrado = datos[28..];
    byte[] plano = new byte[cifrado.Length];
    try
    {
        aes.Decrypt(nonce, cifrado, tag, plano);
        Console.WriteLine($"\n✅ Descifrado: \"{Encoding.UTF8.GetString(plano)}\"");
    }
    catch (AuthenticationTagMismatchException)
    {
        Console.WriteLine("\n❌ No se pudo descifrar: contraseña incorrecta o llave distinta. (Esperado si usaste otra contraseña)");
    }
    finally
    {
        CryptographicOperations.ZeroMemory(plano);
    }
}

// ─── Utilidades ──────────────────────────────────────────────────────────────

static async Task<byte[]> Firmar(KeyCredential credential, byte[] datos)
{
    var resultado = await credential.RequestSignAsync(CryptographicBuffer.CreateFromByteArray(datos));
    if (resultado.Status != KeyCredentialStatus.Success)
        throw new InvalidOperationException($"La firma falló: {resultado.Status}");
    return ToBytes(resultado.Result);
}

static byte[] ToBytes(IBuffer buffer)
{
    CryptographicBuffer.CopyToByteArray(buffer, out byte[] bytes);
    return bytes;
}

// Nunca imprimimos la firma (ES el secreto); solo los primeros bytes de su SHA-256.
static string Huella(byte[] datos) => Convert.ToHexString(SHA256.HashData(datos))[..16];

static string LeerOculto()
{
    var sb = new StringBuilder();
    while (true)
    {
        var tecla = Console.ReadKey(intercept: true);
        if (tecla.Key == ConsoleKey.Enter) break;
        if (tecla.Key == ConsoleKey.Backspace)
        {
            if (sb.Length > 0) { sb.Length--; Console.Write("\b \b"); }
            continue;
        }
        if (!char.IsControl(tecla.KeyChar)) { sb.Append(tecla.KeyChar); Console.Write('•'); }
    }
    Console.WriteLine();
    return sb.ToString();
}