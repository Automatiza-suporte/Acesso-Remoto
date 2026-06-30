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
| Handshake de chave | **ECDH P-256 (BCL) + HKDF + AES-256-GCM**, com **SAS** verificado pelos usuários. PAKE documentado como troca futura atrás de `SessionCrypto`. |
| Escala | Single-node agora; caminho multi-node documentado, não construído (YAGNI) |

> **Nota de decisão (travada na fase de plano):** o spec original previa PAKE (SPAKE2/CPace) com fallback ECDH+SAS. Ao concretizar, escolhemos **ECDH+SAS** porque o .NET BCL **não** tem PAKE de primeira classe e libs de terceiros são escassas/não auditadas — escrever PAKE à mão seria criptografia caseira de risco. O `ECDiffieHellman` (P-256) do BCL é sólido e auditável. Consequência: o pareamento **não** precisa mais separar `nameplate + segredo` (isso existia só para esconder a senha do relay no PAKE); o código volta a ser **6 dígitos simples** atribuídos pelo relay.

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
- `PairingRegistry` — código de 6 dígitos → conexão pendente, com TTL e expiração; uso único.
- `RelaySession` — dois `WebSocket` + loop de cópia bidirecional com buffers reusáveis.
- `RateLimiter` — anti-brute-force em `Register`/`Join` por IP.
- Endpoint `/health` + log estruturado (nunca loga conteúdo).

### Adições ao `RemoteAccess.Common` (reusado nas duas pontas)

- `RelayChannel` — implementa a interface de canal atual sobre `ClientWebSocket`
  em vez de `NetworkStream`. Como o `MessageChannel` já abstrai um `Stream`
  duplex, o restante do protocolo não muda.
- `PairingProtocol` — formato de fio dos frames de controle `Register` / `Registered` / `Join` / `Paired` / `Error` (compartilhado por cliente e relay).
- `SessionCrypto` — handshake ECDH P-256 + derivação HKDF + cálculo do SAS.
- `EncryptedChannel` — embrulha o canal cifrando/decifrando cada mensagem
  (AES-256-GCM, nonce por mensagem, número de sequência contra replay).

### Mudanças no Host (cliente) e Viewer (analista)

- Novo bootstrap: `dial wss → Register/Join → ECDH+SAS → EncryptedChannel → roda a
  sessão existente`. `HostConnection`/`ViewerConnection` perdem o setup de
  `TcpListener`/`TcpClient` e ganham esse bootstrap.
- Captura/input/clipboard/arquivos (o miolo do MVP) ficam **intactos**.

## Protocolo de pareamento

Frames de controle trafegam em claro **por dentro do TLS** (o relay precisa
lê-los para rotear); todo o resto é opaco para o relay.

1. **Host conecta** → envia `Register` → relay **atribui um código único de 6
   dígitos**, guarda entrada pendente com TTL (~2–3 min) e responde `Registered{code}`.
2. **Host mostra o código de 6 dígitos** ao usuário.
3. Usuário dita o código ao analista.
4. **Viewer** envia `Join{code}` → relay casa pelo código, liga os dois sockets
   num `RelaySession`, manda `Paired` aos dois e vira pump cego.

O código é apenas um **token de encontro** (rendezvous): a confidencialidade vem
do ECDH (relay passivo nunca calcula o segredo) e a defesa contra MITM ativo vem
do SAS. Por isso o relay pode atribuir o código sem comprometer a segurança E2E.

**Casos de borda:** código expirado/inexistente → `Error{NoSuchSession}`; código
já pareado → `Error`; host caiu antes do join → limpeza; código é uso único;
rate-limit de `Register`/`Join` por IP.

## Criptografia ponta-a-ponta

- Após `Paired`, cada ponta gera um par **ECDH efêmero P-256** (`ECDiffieHellman`
  do BCL) e troca a chave pública *através* do relay. Cada lado deriva o segredo
  bruto (`DeriveRawSecretAgreement`) e passa por **HKDF-SHA256** para obter chaves
  **AES-256-GCM** (uma por direção) + material do SAS. O código de 6 dígitos entra
  no `info` do HKDF como defesa em profundidade.
- Cada mensagem do `Common` é cifrada com nonce próprio derivado de um **número de
  sequência monotônico** por direção (proteção contra replay e reordenação).
- **Relay passivo/curioso:** não tem as chaves privadas, nunca calcula o segredo
  ECDH → só vê bytes embaralhados. É o cenário realista de um VPS próprio.

### SAS — defesa contra MITM ativo

ECDH sozinho não detecta um relay **ativamente malicioso** que faça duas trocas
ECDH (uma com cada ponta). Para fechar isso com um código curto, derivamos um
**SAS (Short Authentication String)** do hash do *transcript* (as duas chaves
públicas trocadas). O SAS aparece nas duas pontas; o cliente confirma verbalmente
com o analista que **os dois SAS batem**. Se o relay fez MITM, as chaves públicas
vistas por cada lado diferem → SAS diferente → detectado. É o que dá a garantia
E2E mesmo contra relay malicioso, com leve atrito de UX (uma confirmação única).

### `SessionCrypto` isola a primitiva

Toda a lógica de handshake fica atrás de `SessionCrypto`/`SessionKeys`. Se no
futuro surgir uma lib PAKE (SPAKE2/CPace) sólida e auditada em .NET, ela entra
sem tocar no resto (eliminaria o passo de SAS). Não construído agora (YAGNI).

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
- Rate-limit em `Register`/`Join`; limites de tamanho de frame; `try/finally`
  fechando sockets sempre.

## Estratégia de testes (TDD, como no MVP)

- **`Common`:** ECDH deriva a mesma chave nos dois lados; SAS igual quando as
  chaves batem e diferente sob MITM simulado; `EncryptedChannel` round-trip +
  rejeita replay e adulteração; frames de `PairingProtocol`.
- **`Relay`:** `PairingRegistry` (TTL, uso único, colisão de código);
  `RelaySession` bombeia bytes opacos nos dois sentidos; `RateLimiter`.
- **Integração:** dois `ClientWebSocket` reais contra um relay em memória
  (Kestrel `TestServer`/porta efêmera) — register/join/pareia, ECDH+SAS, e uma
  mensagem cifrada atravessa íntegra (e o relay só observa ciphertext). Mesmo
  estilo dos testes de integração atuais.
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
