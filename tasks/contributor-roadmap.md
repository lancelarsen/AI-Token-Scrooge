# Contribution Roadmap

Contributions are welcome. These are open tasks, not promises of provider availability or delivery dates. Check the current implementation and related issues before starting. Older implementation cards remain in [Implementation Tasks](todo.md) and [History Tasks](history-todo.md).

## Reset Horizon

Check that each dashed pace line follows its account filter and ends at the exact quota reset time. When the previous monthly reset is missing from history, verify that the guide starts one UTC calendar month before the next reset.

Verify that changing history retention updates the chart and navigator together. Check the earliest available sample at both desktop and narrow widths, including ranges that cross daylight saving time.

## Additional Providers

The Chrome preview now includes in-app installation help, a bundled extension folder, and the Token Baron toolbar icon. User screenshots confirmed initial API credit connection and balance display on November 17, 2026. Background refresh, restart, and broader acceptance remain open in the linked checklist.

- [ ] Complete [OpenAI API Credit-Pool Acceptance](../docs/providers/openai-api-credits.md) using the [Chrome Extension Preview](../docs/chrome-api-credits.md): extension/host installation, account and organization confirmation, accurate balances and expiration, background refresh, restart, and native visual checks. Track the full organization pool; do not infer subscription-benefit attribution. Chrome Web Store publishing and integration of the bridge into the ordinary installer remain separate distribution work. Extension 0.1.4 corrects inactive consumed grants with null expiry; 0.1.3 adds current-grant accounting and monthly rollover fixtures; 0.1.2 adds startup and popup recovery tests; the December 4 missing-receiver failure still requires confirmation in the existing Chrome profile after reload.

Each candidate starts with the evidence and acceptance process in [Provider Integration](../docs/integration.md). Research should establish the product, sign-in method, read-only usage source, units, allowance, timestamps, account scope, and permission requirements. No inference request may be used as a usage probe.

- [ ] Grok / xAI: investigate consumer subscription usage separately from API billing; document whether a supported browser or CLI connection can expose usable quota data
- [ ] Google Gemini: investigate the specific consumer or developer product and its available usage source before proposing a connector
- [ ] Cursor: investigate account usage, allowances, reporting delay, and safe sign-in support
- [ ] Windsurf: investigate account usage, plan semantics, refresh times, and safe sign-in support
- [ ] Other community-requested services: open a proposal with read-only data-source evidence and account-isolation expectations

A provider is ready only after mapping and failure tests, identity/scope isolation, reconnect/removal, native UI reuse, and read-only live reconciliation. Unsupported fields must stay unknown. A model's existence or an inference SDK does not establish usage-monitoring support.

## Live Provider Testing

- [ ] Verify Devin reconnection after Okta returns to Preferences. Confirm the same account shows monthly usage and that a missing User ID produces a different message from missing ACU data.

- [ ] Extend Copilot managed-quota live verification to Enterprise, no-personal-limit pools, and organization-blocked usage. One Business user quota was read successfully; synthetic cases do not establish live acceptance. See [Business and Enterprise User Quotas](../docs/github-sign-in.md#business-and-enterprise-user-quotas).

- [ ] Extend Devin Enterprise live verification to another tenant, expired SSO, and independent simultaneous users. The read-only integration uses personal My Analytics and a Scrooge-owned browser profile.
- [ ] Test reconnecting and removing accounts across the integrated providers
- [ ] Verify that multiple connected accounts remain isolated during usage updates and credential renewal
- [ ] With two live accounts due for refresh, confirm that the faster account updates on the Windows dashboard while the slower provider is still responding. Repeat with a manual refresh during a scheduled read. See [Orchestration and Concurrency](../docs/architecture.md#orchestration-and-concurrency).
- [ ] Compare reported usage with the provider's own usage screen for supported account types

## Credential Protection

- [ ] Execute the [Credential Protection Plan](credential-protection-plan.md): retain Codex keyring and GitHub DPAPI, verify/harden Claude file permissions, and review optional encryption and GitHub PKCE compatibility. Keep documented behavior separate from verified release evidence

## Windows Installer

Portable update retries now compare an interrupted installation with the freshly verified package. Native acceptance still needs a locked version pointer and a retry with the rebuilt launcher. The [Update Guide](../docs/app-updates.md) defines the release and native acceptance requirements; this does not complete the signed-installer task below.

- [ ] Provide a signed Windows installer

Use [Contributing](../CONTRIBUTING.md) to propose scope and report verification. Mark an item complete only with evidence appropriate to the behavior, not solely because a scaffold or fixture exists.
