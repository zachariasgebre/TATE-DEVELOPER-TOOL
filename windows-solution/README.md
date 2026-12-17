# TATE Developer Activation Manager

Offline Windows desktop application (.NET 10, WPF, SQLite, Windows DPAPI, Ed25519) for issuing, managing, and locally auditing cryptographic installation activations for TATE Android and iOS driver applications.

## Solution Structure
- `src/TateActivationManager.Core`: Offline domain models, SQLite schema & embedded migrations, Argon2id password hashing, Windows DPAPI protection, Ed25519 signing/verification, and repository/service layers.
- `src/TateActivationManager.App`: Windows WPF desktop UI (Initial Setup Wizard, Administrator Login, Inactivity Lock, Dashboard, Generate Activation + QR Code, Installations Table, Activation Limits, Security & Keys, About).
- `tests/TateActivationManager.Tests`: Automated xUnit test suite covering valid/invalid signatures, payload tampering, installation UUID mismatch, duplicate prevention & explicit reissue, installation limit enforcement, password authentication/change/inactivity lock, and revocation records.
- `installer/TateActivationManager.iss`: Inno Setup script for building a standalone Windows `.exe` installer.

## Offline Driver Verification Contract
Each token follows the deterministic envelope:
```
TATE1.<base64url(canonical_utf8_json_payload)>.<base64url(ed25519_signature)>
```
1. The driver app embeds **only** the 32-byte Ed25519 public key (Base64 from Security & Keys).
2. The private key is DPAPI-encrypted on the developer workstation and never leaves it.
3. On Android/iOS, verify the signature over ASCII bytes of `TATE1.<payload_b64url>`, decode payload JSON, check `installation_id` equals the device installation UUID, and check `expires_at_utc` if present.
