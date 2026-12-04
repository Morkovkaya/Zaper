# FACEIT game profiles (3.8.6)

Settings > Game mode offers the previous profile and two profiles based on Flowseal 2.0.0 (tag 7c8937d):

- FACEIT: игровой (`flowseal-alt12`): all UDP payloads, outgoing packet numbers <= 4, ten copies of the original game fake.
- FACEIT: альтернативный (`flowseal-exp`): the same scope, five QUIC 4pda fake copies followed by five game fake copies.

The game preset uses flowseal-alt12. It does not replace the selected TCP/Discord/QUIC strategy. IP exclusions and application exclusions still apply. The previous profile remains selectable for rollback.

`files/faceit-game-include.txt` supplements IPSet only in these two game UDP profiles; it contains the supplied Warmup server addresses. Standard IPSet updates do not replace this file. No HTTP, TCP or Discord profile uses this additional list.

Validation covers engine dry-run, unchanged non-game profiles, isolated installation and UI checks. A2S replies establish UDP query reachability, not CS2/FACEIT authentication or successful match entry. Actual match entry must be tested in CS2 with one zapret installation active.
