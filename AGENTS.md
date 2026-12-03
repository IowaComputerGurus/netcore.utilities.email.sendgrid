# AGENTS.md

Guidance for AI coding agents working **in this repository** and in applications that **use** `ICG.NetCore.Utilities.Email.SendGrid`.

## Using this provider in an application (no secrets needed)

- Never ask for, or commit, a SendGrid secret to make email work locally or in tests.
- Register as usual: `services.UseIcgNetCoreUtilitiesEmailSendGrid(configuration);`
- Outside Production, leave `SendGridServiceOptions:SendGridApiKey` unset: every email is **captured** to `.email-outbox/` instead of being sent, and a warning is logged. Or set the mode explicitly:
  ```json
  { "EmailDeliveryOptions": { "Mode": "Capture" } }
  ```
- Captured files: `*.json` (metadata), `*.html` (rendered body) and `*.payload.json` (SendGrid-native payload). The newest files have the largest timestamp prefix.
- To verify an email was sent, use one of these from [ICG.NetCore.Utilities.Email](https://github.com/IowaComputerGurus/netcore.utilities.email#ai-agents-mcp-server-icg-email-outbox):
  - **MCP server** `icg-email-outbox` (`dnx ICG.NetCore.Utilities.Email.OutboxMcp --yes`): `clear_outbox`, trigger the feature, then `list_emails` / `get_email latest`.
  - **HTTP** (when the app calls `app.MapIcgEmailOutbox()` from `ICG.NetCore.Utilities.Email.AspNetCore`): `GET /_dev/emails/api/emails`.
  - **Tests**: `services.UseIcgEmailCapture()` + `outbox.ShouldHaveSentAsync(...)` from `ICG.NetCore.Utilities.Email.Testing`.
- Never set `EmailDeliveryOptions:AllowNonLiveModeInProduction` to make something work. Any non-`Live` mode in Production is meant to fail at startup.
- `AdditionalApiKeys` entries are resolved per sender; a missing entry resolves to no key (and is captured outside Production) rather than throwing.

## Working on this repository

- Solution: `src/NetCore.Utilities.Email.SendGrid.sln`. Run commands from `src/`.
- Build: `dotnet build NetCore.Utilities.Email.SendGrid.sln`. Test: `dotnet test NetCore.Utilities.Email.SendGrid.sln`. Tests need no SendGrid credentials.
- Package versions are managed centrally in `Directory.Packages.props` (repository root). Add `<PackageReference Include="..." />` without a version, and add the version there.
- Projects:
  - `NetCore.Utilities.Email.SendGrid` – the provider. `DeliveryModeSendGridSender` wraps the low-level sender and asks `IEmailDeliveryModeResolver` (core package) whether to send, capture or redirect. `SendGridMessageCaptureConverter` turns the native message into a `CapturedEmail`.
  - `NetCore.Utilities.Email.SendGrid.Tests` – xUnit tests
- Delivery modes, the outbox and production safety rules live in the core repository, [netcore.utilities.email](https://github.com/IowaComputerGurus/netcore.utilities.email). Change behavior there, not here.
- Pull request descriptions start with `* fixes #<issue>` for each issue resolved.
