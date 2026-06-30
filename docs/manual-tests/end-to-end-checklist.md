# End-to-end manual test (two machines over the VPN)

Run with two Windows machines (or two VMs) both joined to the VPN. One runs the Host, the other the Viewer.

## Setup
- [ ] Both machines are on the VPN and can ping each other's VPN IP.
- [ ] TCP port 7890 is allowed through the Windows firewall on the Host machine.

## Connect
- [ ] Host shows its VPN IPv4 (with :7890) and a 6-digit session password.
- [ ] Viewer: enter the Host's VPN IP and the password -> connects; status reaches "Conectado." on both.
- [ ] Viewer: enter a wrong password -> rejected; Host stays waiting (with a fresh password after the failed attempt closes).

## Screen
- [ ] The remote screen renders in the Viewer and updates as content changes on the Host.
- [ ] Latency is acceptable for support use; no runaway memory growth over several minutes.

## Mouse & keyboard
- [ ] Cursor moves to the correct location regardless of the Viewer window size.
- [ ] Left/right/middle click, drag, and wheel scroll work.
- [ ] Typing and modifier combos (Ctrl+C, Alt+Tab, Shift) work on the Host.

## Clipboard
- [ ] Copy text on the Host -> paste on the Viewer.
- [ ] Copy text on the Viewer -> paste on the Host.
- [ ] No copy/paste echo loop.

## File transfer
- [ ] Viewer "Enviar arquivo" -> file arrives in the Host's Documents\AcessoRemoto and is byte-identical.
- [ ] A large file (e.g. 50+ MB) transfers without freezing the screen stream.

## Disconnect / recovery
- [ ] Closing the Viewer returns the Host to "Sessão encerrada." and it accepts a new connection with a new password.
- [ ] Pulling the VPN/network on either side ends the session cleanly on both (no hang, no crash).
