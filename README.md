# YesOrYesVault

Gestor de contraseñas **zero-trust** para Windows.
Para entrar, tiene que haber *yes or yes* dos factores: tu contraseña maestra **y** tu huella.

## Modelo de seguridad

- **Zero-knowledge:** el servidor (Firebase) solo guarda datos cifrados. Nunca ve tu contraseña ni tus llaves privadas.
- **Bóvedas con sobre digital:** cada bóveda tiene una clave AES-256 aleatoria, cifrada con la llave pública RSA de cada miembro (RSA-OAEP).
- **Credenciales:** cifradas con AES-256-GCM, con un IV único por operación.
- **Doble factor criptográfico:** la llave privada RSA se cifra con una KEK derivada de
  `Argon2id(contraseña) ‖ secreto del TPM`, que se libera con tu huella mediante Windows Hello.
  Robar la base de datos y adivinar la contraseña no basta.
- **Multi-dispositivo:** cada PC registrada tiene su propia copia cifrada de la llave; los equipos se pueden revocar.
- **Recuperación:** un código de recuperación (más la contraseña) permite registrar un equipo nuevo.

## Stack

- .NET 10 · Avalonia UI · CommunityToolkit.Mvvm
- Firebase Auth + Firestore (REST)
- System.Security.Cryptography · Argon2id · Windows Hello (TPM)
