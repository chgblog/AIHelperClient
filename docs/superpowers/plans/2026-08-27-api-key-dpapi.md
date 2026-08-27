# API Key DPAPI Implementation Plan

> **For agentic workers:** REQUIRED: Use superpowers:subagent-driven-development (if subagents available) or superpowers:executing-plans to implement this plan. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Store provider API keys using versioned Windows DPAPI ciphertext while preserving legacy settings compatibility.

**Architecture:** A focused `SecretProtectionService` owns DPAPI calls and format handling. `AiProvider` delegates JSON persistence to that service while keeping its in-memory `ApiKey` contract unchanged; `SettingsService` continues to provide atomic settings writes and broken-file backup.

**Tech Stack:** C#, .NET Framework 4.8, WPF, Newtonsoft.Json, Windows `System.Security.Cryptography.ProtectedData`.

---

## Chunk 1: Protection Boundary

### Task 1: Add behavior tests

**Files:**
- Create: `AIHelper.Tests/AIHelper.Tests.csproj`
- Create: `AIHelper.Tests/SecretProtectionTests.cs`
- Modify: `AIHelper_Client.sln`

- [x] Write tests for versioned ciphertext, round-trip provider JSON, legacy formats, and invalid ciphertext.
- [x] Run the focused test command and confirm it fails because the new protection boundary does not exist yet.

### Task 2: Implement DPAPI service

**Files:**
- Create: `AIHelper/Services/SecretProtectionService.cs`

- [x] Implement `dpapi:v1:` protection with `DataProtectionScope.CurrentUser` and application entropy.
- [x] Accept old `dpapi:` and unprefixed legacy plaintext values.
- [x] Throw a generic cryptographic/configuration exception for malformed or undecryptable protected values without including the key.
- [x] Run the focused tests and confirm they pass.

## Chunk 2: Provider Integration

### Task 3: Delegate provider persistence

**Files:**
- Modify: `AIHelper/Models/AiProvider.cs`

- [x] Remove direct DPAPI implementation from the model.
- [x] Keep `ApiKey` ignored in JSON and route `ProtectedApiKey` through `SecretProtectionService`.
- [x] Run all focused tests again.

### Task 4: Build and inspect persisted format

**Files:**
- No production file changes.

- [x] Build Debug and Release configurations.
- [x] Verify the serialized provider contains `dpapi:v1:` and not the plaintext API key.
- [x] Review the diff for accidental secret/log output.
