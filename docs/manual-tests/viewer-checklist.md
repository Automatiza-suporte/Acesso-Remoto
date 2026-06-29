# Viewer manual test checklist

## Connection (ViewerConnection)
- [ ] Correct IP + password connects and shows "Conectado."; wrong password shows "Senha incorreta."
- [ ] Unreachable IP surfaces a clear error rather than hanging forever.
- [ ] Host disconnecting returns the Viewer to the connect screen.

## Live session (RemoteWindow)
- [ ] The remote screen appears and updates as it changes on the host.
- [ ] Mouse move/click/drag/scroll control the remote cursor accurately at any window size.
- [ ] Keyboard typing and modifier combos reach the remote machine.
- [ ] Copy on one machine, paste on the other (both directions).
- [ ] "Enviar arquivo" transfers a file; it appears in the host's Documents\AcessoRemoto and matches.
