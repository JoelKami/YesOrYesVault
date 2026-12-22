# Formato de respaldo `.yoyv` (versión 1)

Archivo binario con un encabezado visible y un contenido cifrado. Ocultar el algoritmo no aporta seguridad (principio de Kerckhoffs): lo que protege el archivo es la clave, no el secreto del formato.

## Estructura

| Bytes | Contenido |
|---|---|
| 4 | Firma `YOYV` |
| 1 | Versión del formato (`1`) |
| 4 | Largo del encabezado *N* (entero de 32 bits, little endian) |
| *N* | Encabezado: JSON UTF-8 |
| 12 | Nonce del contenido |
| resto | Contenido cifrado con AES-256-GCM, con el tag de 16 bytes al final |

## Cifrado

- El contenido se cifra **una sola vez** con una clave aleatoria del archivo, *K* (AES-256-GCM).
- El **encabezado completo** es el *associated data* de AES-GCM. Si se modifica un solo byte (alcance, protecciones o parámetros), el contenido ya no se descifra.
- Las protecciones solo guardan *K*, cada una a su manera. Con cualquiera de ellas se abre exactamente el mismo contenido:
  - **`cuenta`** (siempre): *K* sellada con RSA-OAEP-SHA256 usando la llave pública de una cuenta. Un respaldo personal lleva el sobre del dueño. Uno de organización lleva un sobre por cada administrador activo al momento de exportar.
  - **`contrasena`** (opcional): KEK = Argon2id(contraseña, salt aleatorio de 16 bytes, 256 MiB / 3 iteraciones / 4 hilos). *K* se cifra con AES-256-GCM usando esa KEK. El *associated data* es `YesOrYesVault/v1/respaldo/clave`.
- Al leer un archivo, los parámetros de Argon2id se limitan: memoria de 8 MiB a 2 GiB, de 1 a 20 iteraciones y de 1 a 16 hilos. Así un archivo manipulado no puede congelar el equipo.

## Encabezado (ejemplo)

```json
{
  "formato": "yoyv",
  "version": 1,
  "creado": "2026-12-22T18:40:00+00:00",
  "alcance": { "tipo": "organizacion", "orgId": "aB3…" },
  "exportadoPor": "uid…",
  "contenido": { "alg": "AES-256-GCM" },
  "protecciones": [
    { "tipo": "cuenta", "uid": "uid…", "alg": "RSA-OAEP-SHA256", "claveEnvuelta": "base64…" },
    { "tipo": "contrasena", "kdf": "argon2id", "memoriaKiB": 262144, "iteraciones": 3, "paralelismo": 4,
      "salt": "base64…", "nonce": "base64…", "claveEnvuelta": "base64…" }
  ]
}
```

En un respaldo personal, `alcance` es `{ "tipo": "personal" }`. El nombre de la organización no aparece en el encabezado: va cifrado en el contenido.

## Contenido (descifrado)

Respaldo **personal**: una sola bóveda, sin `organizacion`.

```json
{
  "bovedas": [
    {
      "id": "personal",
      "nombre": "Mi bóveda",
      "categorias": [ { "id": "…", "nombre": "Trabajo" } ],
      "credenciales": [
        {
          "id": "…", "nombre": "GitHub", "usuario": "joel", "contrasena": "…", "url": "github.com",
          "notas": "", "categoria": "…", "modificada": "2026-12-20T10:00:00+00:00",
          "historial": [
            { "nombre": "GitHub", "usuario": "joel", "contrasena": "…", "url": "github.com",
              "notas": "", "categoria": "…", "guardada": "2026-11-02T09:00:00+00:00" }
          ]
        }
      ]
    }
  ]
}
```

Respaldo de **organización**: solo sus bóvedas compartidas (las que quien exporta puede abrir), nunca la personal.

```json
{
  "organizacion": { "id": "aB3…", "nombre": "Equipo de Ciberseguridad" },
  "bovedas": [
    { "id": "f1c…", "nombre": "General", "categorias": [ … ], "credenciales": [ … ] },
    { "id": "9d2…", "nombre": "Servidores", "categorias": [ … ], "credenciales": [ … ] }
  ]
}
```

En el contenido, `organizacion` solo existe en los respaldos de organización. Los `id` son los mismos que los documentos de Firestore. Con ellos se compara contra la bóveda actual; si no coinciden, se busca por nombre y sitio web.
## Restaurar

Abrir un respaldo no importa nada por sí solo. Las credenciales que se eligen se crean como **nuevas**: llevan un id nuevo y conservan su historial. Las categorías se buscan por nombre en la bóveda destino y, si no existen, se crean.
