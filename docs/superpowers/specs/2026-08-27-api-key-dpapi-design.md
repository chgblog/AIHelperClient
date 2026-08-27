# API Key DPAPI Storage Design

**Date:** 2026-08-27

## Goal

Store provider API keys encrypted at rest in `%APPDATA%\AIHelper.Client\settings.json` using Windows DPAPI, while keeping the existing provider request flow unchanged.

## Design

- Add `SecretProtectionService` under `AIHelper/Services/` as the single boundary for API-key protection.
- Use `ProtectedData.Protect` and `ProtectedData.Unprotect` with `DataProtectionScope.CurrentUser` and a fixed application-specific entropy value.
- Persist only a versioned value with the `dpapi:v1:` prefix. The plaintext `ApiKey` property remains ignored by Newtonsoft.Json and is used only in memory by the request/UI code.
- Continue accepting the existing `dpapi:` format and legacy plaintext values during deserialization. The next settings save rewrites them as `dpapi:v1:` ciphertext.
- Treat malformed or undecryptable DPAPI values as a configuration-load error instead of silently replacing the key with an empty string. Existing settings backup behavior remains responsible for preserving the broken file.

## Data Flow

1. Settings JSON deserialization assigns the stored `ApiKey` value to the provider's protected backing property.
2. The protection service decrypts DPAPI values or returns legacy plaintext for migration.
3. Provider consumers continue reading the in-memory `ApiKey` property.
4. Settings serialization calls the protected backing property and writes only DPAPI ciphertext.

## Testing

- Protecting a non-empty key produces a versioned ciphertext that does not contain the plaintext.
- A protected key round-trips through `AiProvider` JSON serialization.
- Existing `dpapi:` values and legacy plaintext values remain readable.
- Invalid protected values fail explicitly instead of becoming empty strings.

## Security Boundary

DPAPI `CurrentUser` binds the stored key to the Windows user profile. Copying the settings file to another Windows user or machine does not make the API key portable or decryptable. The API key necessarily exists in process memory while constructing authenticated requests.
