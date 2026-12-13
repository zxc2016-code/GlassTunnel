# Security & Safety

GlassTunnel is a **read-only** monitoring tool. It does not overclock, change voltages,
modify power limits, or write fan curves. It does not inject into games, read game
memory, or provide cheats.

## Reporting

Please open a GitHub Issue for non-sensitive bugs. For sensitive reports (e.g. a way to
make the tunnel service access unintended hosts), contact the maintainer privately first
and avoid posting working exploit details.

## Risk notes

| Area | Risk | Mitigation |
|---|---|---|
| In-game overlay | Some anti-cheat software may flag a topmost transparent window | Overlay is **off by default**; use Desktop Preview or borderless windowed mode |
| LibreHardwareMonitor | Kernel driver may be blocked by HVCI / vulnerable-driver list | Shows `N/A` instead of bypassing; no driver is bundled |
| ETW FPS | Requires administrator; event IDs vary by Windows version | Experimental; degrades gracefully |
| GlassTunnel | Application-layer TCP relay, **not** a TUN/TAP VPN | Key check + optional AES; use only for legitimate game co-op; never for scanning/attacking |
| Plugins | Config-driven JSON, no arbitrary code | Import validates structure; global pause; plugins cannot touch the filesystem/network by themselves |

## Legal

Do not use GlassTunnel for unauthorized access, network attacks, game cheating, or
circumventing anti-cheat. The project is provided under the MIT License, without warranty.
