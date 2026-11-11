# Security policy

Fenix is pre-release software. Security reports are taken seriously even while
the public API is unstable.

## Supported versions

| Version | Supported |
|---|---|
| `main` branch | Yes, fixes land here first |
| Latest published preview | Best effort (no package has been published yet) |
| Older previews | No |

There is no long-term support branch. Release and versioning rules are in
[docs/release-checklist.md](docs/release-checklist.md).

## Reporting a vulnerability

Do not open a public issue, discussion, or pull request for a vulnerability.

Use GitHub private vulnerability reporting:

1. Open the repository Security tab.
2. Choose "Report a vulnerability".
3. Include the affected commit or version, operating system, backend
   (SDL/WebGPU), reproduction steps, and impact.

If the report involves a third-party package, report it to that project as well
and link the advisory here.

Never include real API keys, ChatGPT tokens, or other credentials in a report.
Describe where a token was exposed instead of pasting it.

## What to expect

- Acknowledgement within three business days.
- An initial severity and scope assessment within seven business days.
- A fix or mitigation plan for confirmed issues, coordinated with the reporter.
- Credit in the advisory unless the reporter asks to stay anonymous.

## Scope

In scope:

- Fenix source, packages, templates, and samples.
- The designer, Studio, and AI layer, including credential handling.
- Native interop and platform integration code maintained in this repository.

Out of scope:

- Vulnerabilities in SDL3, Silk.NET, wgpu-native, FreeType, .NET, or other upstream dependencies
  (report them upstream; we will track the advisory).
- Issues that require a compromised machine or an already-exposed token.
- Social engineering and denial-of-service against third-party services.

## Handling secrets

Fenix is BYOK. Provider keys and ChatGPT plan tokens are kept outside the
workspace: in the operating system credential store where one is used, otherwise
in a file under the user's profile (protected with DPAPI on Windows). They must
never appear in logs, design documents, code, or commits. Report any place where
a token was written unexpectedly as a vulnerability. See `docs/ai-chatgpt.md`
for the token storage model.
