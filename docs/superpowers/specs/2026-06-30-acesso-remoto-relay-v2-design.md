# Acesso Remoto v2 — Arquitetura de Relay (sem VPN)

**Data:** 2026-06-30
**Status:** Design aprovado (brainstorming)
**Antecede:** `2026-06-26-acesso-remoto-design.md` (MVP v1, conexão direta por VPN)

## Objetivo

Permitir que cliente e analista se conectem **sem VPN**, ambos saindo para um
**relay público em Linux** que os pareia por uma senha de sessão e então repassa
o tráfego de forma **cega** (criptografia ponta-a-ponta). Substitui o modo de
conexão direta por IP do MVP.

```
Cliente (Host.exe)  ──wss://relay:443──┐
                                        ├──► Relay (Linux) ── pareia por código ──► cano cego
Analista (Viewer.exe) ─wss://relay:443─┘
```

## Decisões (definidas no brainstorming)

| Tema | Decisão |
|---|---|
| Hospedagem | VPS/cloud Linux próprio (IP público) |
| Pareamento | Senha de sessão de 6 dígitos, **atendido** (cliente dita o código ao analista) |
| Modo de conexão | **Só relay** — abandona o modo VPN/IP direto do MVP |
| Transporte | **WebSocket sobre TLS (`wss://`) na porta 443** |
| Criptografia | **Relay cego (E2E)** — relay só vê bytes cifrados |
| Handshake de chave | **PAKE (SPAKE2/CPace)** com a senha; fallback **ECDH (X25519) + SAS** |
| Escala | Single-node agora; caminho multi-node documentado, não construído (YAGNI) |

### Por que WebSocket/TLS na 443 (e não TCP cru ou WebRTC)

- **TCP cru na 443** reaproveitaria mais código, mas é bloqueado por proxies
  corporativos que só liberam HTTPS de verdade (exigem TLS/CONNECT). Sem VPN, o
  cliente pode estar em qualquer rede — travessia é o fator decisivo.
- **WebRTC/P2P + TURN** escala melhor (banda do servidor ≈ zero quando há P2P),
  mas adiciona complexidade enorme (ICE/STUN/TURN/DTLS, libs .NET problemáticas no
  Windows). Fica documentado como otimização futura de escala extrema.
- **WebSocket/TLS** na 443 parece HTTPS na rede → melhor travessia de
  firewall/proxy; TLS "de graça" via Kestrel + Let's Encrypt; mantém o protocolo
  atual como payload interno.

## Arquitetura e componentes

Três peças, sendo uma nova. O relay é "burro" e cego; toda a inteligência
(protocolo, cripto) vive no `Common`, compartilhado pelas duas pontas.

### Novo projeto: `RemoteAccess.Relay` (`net8.0`, roda em Linux)

App ASP.NET Core / Kestrel com endpoint WebSocket na 443 (TLS via Let's Encrypt).
Responsabilidades: aceitar conexões, ler **só** o frame de pareamento, casar as
duas pontas e virar **pump bidirecional cego**. Nunca decifra conteúdo.

Unidades internas:
- `PairingRegistry` — código/nameplate → conexão pendente, com TTL e expiração; uso único.
- `RelaySession` — dois `WebSocket` + loop de cópia bidirecional com buffers reusáveis.
- `RateLimiter` — anti-brute-force em `REGISTER`/`JOIN` por IP.
- Endpoint `/health` + log estruturado (nunca loga conteúdo).

### Adições ao `RemoteAccess.Common` (reusado nas duas pontas)

- `RelayChannel` — implementa a interface de canal atual sobre `ClientWebSocket`
  em vez de `NetworkStream`. Como o `MessageChannel` já abstrai um `Stream`
  duplex, o restante do protocolo não muda.
- `PairingProtocol` — lado cliente: frames `REGISTER` / `JOIN`.
- `SessionCrypto` — handshake PAKE (fallback ECDH+SAS) + derivação HKDF.
- `EncryptedChannel` — embrulha o canal cifrando/decifrando cada mensagem
  (AES-256-GCM, nonce por mensagem, número de sequência contra replay).

### Mudanças no Host (cliente) e Viewer (analista)

- Novo bootstrap: `dial wss → REGISTER/JOIN → PAKE → EncryptedChannel → roda a
  sessão existente`. `HostConnection`/`ViewerConnection` perdem o setup de
  `TcpListener`/`TcpClient` e ganham esse bootstrap.
- Captura/input/clipboard/arquivos (o miolo do MVP) ficam **intactos**.

## Protocolo de pareamento

Frames trafegam em claro **por dentro do TLS** (o relay precisa lê-los para rotear):

1. **Host conecta** → envia `REGISTER` → relay aloca um **nameplate** (vaga de
   roteamento curta), guarda entrada pendente com TTL (~2–3 min), devolve o nameplate.
2. **Host mostra o código completo** ao usuário = `nameplate + segredo`, onde a
   **parte secreta é gerada localmente e NUNCA vai ao relay**.
3. Usuário dita o código completo ao analista.
4. **Viewer** separa as partes e envia `JOIN{nameplate}` → relay casa pelo
   nameplate, liga os dois sockets num `RelaySession`, manda `PAIRED` aos dois e
   vira pump cego.

**Casos de borda:** nameplate expirado/inexistente → `NO_SUCH_SESSION`; host caiu
antes do join → limpeza; nameplate é uso único; rate-limit de `JOIN` por IP.

## Criptografia ponta-a-ponta

- Após `PAIRED`, as duas pontas rodam um **PAKE (SPAKE2/CPace)** *através* do
  relay, usando a **parte secreta do código** como senha. O relay repassa os bytes
  do handshake mas **nunca soube o segredo** → não consegue MITM offline. No
  máximo **um chute online por sessão** (~1 em 10⁶ para o segredo), e uma
  confirmação de chave que falha **queima a sessão**.
- O PAKE gera segredo forte → HKDF → chaves **AES-256-GCM** (uma por direção).
  Cada mensagem do `Common` é cifrada com nonce próprio + número de sequência
  monotônico (proteção contra replay).
- **Resultado:** o operador do relay só vê bytes embaralhados.

**Separação roteamento × segredo:** o `nameplate` (baixa entropia) é o que o
relay vê e usa para rotear; o `segredo` (parte restante do código) só é usado
localmente no PAKE e jamais trafega para o relay. Isso impede que o relay,
mesmo malicioso, recupere a senha e faça MITM.

### Decisão de implementação do handshake

- **Preferência:** PAKE (SPAKE2/CPace) — senha de 6 dígitos já fica segura, zero
  atrito para o usuário.
- **Fallback:** se não houver lib PAKE sólida em .NET, usar **X25519 ECDH**
  (libsodium via NSec/Geralt) + **SAS (Short Authentication String)**: os dois
  humanos comparam verbalmente uma vez uma palavra/número curto para detectar
  MITM. Mais simples e auditável, com leve atrito de UX.
- A escolha final é travada no plano de implementação (depende da disponibilidade
  da lib); a interface `SessionCrypto` isola o resto do código dessa decisão.

## Servidor relay e escala

- **Single-node** para o v2. Estado de pareamento **em memória**
  (`PairingRegistry`); sessões pareadas viram dois `WebSocket` + loop de cópia.
- **CPU é trivial** (só copia bytes); o gargalo é **banda**. Centenas de sessões
  num único VPS bem dimensionado é viável.
- Desenho **stateless por sessão** habilita o caminho multi-node futuro (vários
  relays atrás de balanceador, pareamento via store compartilhado tipo Redis) —
  **documentado, não construído agora**.
- Sizing de banda: cada stream de tela ativo consome aprox. 1–8 Mbps conforme
  atividade. Ex.: 200 sessões ativas a ~3 Mbps ≈ 600 Mbps sustentados → exige VPS
  com rede forte e transferência generosa/ilimitada. CPU/RAM são folgados.

## Erros e resiliência

- Nameplate expira por TTL; sessão derruba as duas pontas se uma cai.
- Heartbeat existente (Viewer envia a cada 3s; watchdog de read no Host) continua
  valendo para detecção de queda.
- Rate-limit em `REGISTER`/`JOIN`; limites de tamanho de frame; `try/finally`
  fechando sockets sempre.

## Estratégia de testes (TDD, como no MVP)

- **`Common`:** PAKE deriva chave igual nos dois lados / falha com senha errada;
  `EncryptedChannel` round-trip + rejeita replay e adulteração; frames de
  `PairingProtocol`.
- **`Relay`:** `PairingRegistry` (TTL, uso único, colisão de nameplate);
  `RelaySession` bombeia bytes opacos nos dois sentidos; `RateLimiter`.
- **Integração:** dois `ClientWebSocket` reais contra um relay em memória
  (Kestrel `TestServer`/porta efêmera) — register/join/pareia, PAKE, e uma
  mensagem cifrada atravessa íntegra. Mesmo estilo dos testes de integração atuais.
- **Manual (checklist):** travessia por proxy corporativo real; latência sob rede
  ruim; deploy real com certificado TLS.

## Deploy e operação

- VPS Linux com IP público; DNS apontando para `relay.<dominio>`.
- Certificado TLS via Let's Encrypt (Kestrel direto, ou nginx/Caddy na frente).
- Porta 443.
- Rodar como serviço (`systemd`); publicar como app .NET self-contained Linux
  (`-r linux-x64`).
- Host/Viewer recebem a URL do relay por configuração (ex.: arquivo de config /
  embutida no build de distribuição).

## Fora de escopo do v2

- Modo de conexão direta por IP/VPN (removido).
- WebRTC/P2P e TURN (otimização de escala futura).
- Relay multi-node / store compartilhado (caminho documentado, não construído).
- ID fixo por máquina / acesso não-assistido (continua atendido com código efêmero).
- Multi-monitor, DXGI (já fora do MVP).
