# Acesso Remoto — Guia de Deploy e Uso (Relay v2)

Este guia cobre as três pontas do sistema:

1. **Servidor Relay** (Linux, IP público) — o intermediário que pareia as conexões.
2. **Cliente** (Windows) — a máquina que vai ser acessada (quem pede suporte).
3. **Analista** (Windows) — a máquina de quem dá o suporte.

```
Cliente (Host.exe)   ──wss://relay:443/ws──┐
                                            ├──►  Relay (Linux)  ── pareia por código de 6 dígitos
Analista (Viewer.exe) ─wss://relay:443/ws──┘
```

O tráfego entre cliente e analista é **criptografado ponta-a-ponta** (o relay só repassa
bytes embaralhados; nem o dono do servidor vê a tela). Não é necessário VPN nem abrir
portas na rede do cliente — as duas pontas apenas **saem** para o relay pela porta 443.

---

## Pré-requisitos

- **Servidor:** um VPS Linux (x64) com IP público e um **domínio/subdomínio** apontando
  para ele (ex.: `relay.suaempresa.com` com registro DNS `A` → IP do VPS). O domínio é
  necessário para o certificado TLS automático.
- **Cliente e Analista:** Windows 10/11 x64. **Não** precisam ter .NET instalado — os
  executáveis são _self-contained_ (já trazem o runtime).

---

## Parte 1 — Habilitar o Servidor Relay (Linux)

O relay é publicado como um executável _self-contained_ para `linux-x64` (não exige
.NET instalado no servidor). O TLS (porta 443) fica a cargo de um **reverse proxy**
(recomendo o **Caddy**, que emite e renova o certificado Let's Encrypt sozinho); o
relay em si escuta só em `localhost`.

### 1.1 Publicar o binário do relay (na sua máquina de build)

```bash
dotnet publish src/RemoteAccess.Relay/RemoteAccess.Relay.csproj \
  -c Release -r linux-x64 --self-contained true -o publish/Relay
```

Isso gera a pasta `publish/Relay/` com o executável `RemoteAccess.Relay` e suas
dependências. Copie a pasta inteira para o VPS, por exemplo via `scp`:

```bash
scp -r publish/Relay usuario@SEU_VPS:/opt/acesso-remoto-relay
```

### 1.2 Rodar o relay como serviço (systemd)

No VPS, torne o binário executável e crie o serviço:

```bash
sudo chmod +x /opt/acesso-remoto-relay/RemoteAccess.Relay
sudo useradd --system --no-create-home relay || true
sudo chown -R relay:relay /opt/acesso-remoto-relay
```

Crie `/etc/systemd/system/acesso-remoto-relay.service`:

```ini
[Unit]
Description=Acesso Remoto - Relay
After=network.target

[Service]
Type=simple
User=relay
WorkingDirectory=/opt/acesso-remoto-relay
# O relay escuta só no localhost; o Caddy termina o TLS na 443.
Environment=ASPNETCORE_URLS=http://127.0.0.1:8080
ExecStart=/opt/acesso-remoto-relay/RemoteAccess.Relay
Restart=always
RestartSec=3

[Install]
WantedBy=multi-user.target
```

Ative e inicie:

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now acesso-remoto-relay
sudo systemctl status acesso-remoto-relay
```

Teste local (ainda sem TLS):

```bash
curl http://127.0.0.1:8080/health
# → {"status":"ok","pendingPairings":0,"activeSessions":0}
```

### 1.3 TLS na 443 com Caddy (recomendado)

Instale o Caddy (veja https://caddyserver.com/docs/install) e crie um `/etc/caddy/Caddyfile`:

```
relay.suaempresa.com {
    reverse_proxy 127.0.0.1:8080
}
```

O Caddy já faz o _upgrade_ de WebSocket automaticamente e emite/renova o certificado
Let's Encrypt sozinho. Reinicie:

```bash
sudo systemctl restart caddy
```

Abra as portas no firewall do VPS (necessário para o Let's Encrypt e para o tráfego):

```bash
sudo ufw allow 80/tcp
sudo ufw allow 443/tcp
```

Teste de fora:

```bash
curl https://relay.suaempresa.com/health
# → {"status":"ok",...}
```

> **Alternativa (nginx):** se preferir nginx, faça o `proxy_pass http://127.0.0.1:8080;`
> e inclua os cabeçalhos de upgrade de WebSocket (`Upgrade`/`Connection`), além de
> configurar o certificado (ex.: com `certbot`). O Caddy é mais simples para este caso.

### 1.4 A URL final do relay

Depois disso, a URL que cliente e analista vão usar é:

```
wss://relay.suaempresa.com/ws
```

(`wss` = WebSocket sobre TLS; a porta 443 é implícita; o caminho é `/ws`.)

### 1.5 Capacidade

- CPU/RAM do relay são folgados (ele só copia bytes). O gargalo é **banda**: cada sessão
  de tela ativa consome ~1–8 Mbps. Dimensione o plano de transferência do VPS conforme o
  número de sessões simultâneas (ex.: dezenas de sessões ativas → centenas de Mbps
  sustentados). Prefira VPS com tráfego generoso/ilimitado.
- Monitore em `https://relay.suaempresa.com/health` (`activeSessions`, `pendingPairings`).

---

## Parte 2 — Rodar no PC do Cliente (quem será acessado)

1. Entregue ao cliente a pasta `publish/Host/` contendo:
   - `RemoteAccess.Host.exe`
   - `relay.json`
2. **Configure o `relay.json`** (uma única vez, antes de distribuir) com a URL do seu relay:

   ```json
   {
     "relayUrl": "wss://relay.suaempresa.com/ws"
   }
   ```

   Esse arquivo deve ficar **na mesma pasta** do `.exe`.
3. O cliente dá **duplo-clique em `RemoteAccess.Host.exe`**. A janela vai:
   - conectar ao relay e exibir uma **Senha da sessão de 6 dígitos**;
   - mostrar "Aguardando o analista entrar...".
4. O cliente **informa a senha de 6 dígitos ao analista** (por telefone/chat).
5. Quando o analista entrar, aparece uma janela de **Confirmação de segurança** com um
   código. O cliente confere **por voz** com o analista se o código é **idêntico** nos
   dois lados e clica **"Os códigos batem"**. (Se forem diferentes, clicar **Cancelar** —
   pode haver interceptação.)
6. A partir daí o analista vê a tela e controla o mouse/teclado. Para encerrar, o cliente
   fecha a janela.

> Nada precisa ser aberto/liberado no firewall da rede do cliente — a conexão é de saída
> para a porta 443 (a mesma de qualquer site HTTPS).

---

## Parte 3 — Rodar no PC do Analista (quem dá o suporte)

1. Na sua pasta `publish/Viewer/` você tem:
   - `RemoteAccess.Viewer.exe`
   - `relay.json`
2. **Configure o `relay.json`** com a **mesma URL** do relay:

   ```json
   {
     "relayUrl": "wss://relay.suaempresa.com/ws"
   }
   ```

3. Dê **duplo-clique em `RemoteAccess.Viewer.exe`**.
4. Digite a **Senha da sessão (6 dígitos)** que o cliente passou e clique **Conectar**.
5. Aparece a janela de **Confirmação de segurança**. Leia o código em voz alta para o
   cliente; se bater com o que ele vê, clique **"Os códigos batem"** (nos dois lados).
6. Abre a janela da sessão com a tela do cliente. Você pode:
   - **mouse e teclado** — controle direto sobre a imagem;
   - **clipboard** — texto copiado sincroniza;
   - **Enviar arquivo** — botão na barra superior.
7. Para encerrar, feche a janela da sessão.

---

## Fluxo resumido (dia a dia)

1. Cliente abre o `Host.exe` → lê a senha de 6 dígitos.
2. Cliente passa a senha ao analista.
3. Analista abre o `Viewer.exe` → digita a senha → Conectar.
4. Os dois conferem o **código de segurança (SAS)** e confirmam.
5. Sessão ativa. Ao terminar, fecham as janelas.

---

## Solução de problemas

| Sintoma | Causa provável / o que fazer |
|---|---|
| "Configuração do relay inválida (relay.json)" | O `relay.json` não está ao lado do `.exe`, está mal formado, ou a URL está vazia. Verifique o JSON e a URL `wss://.../ws`. |
| "Não foi possível entrar: NoSuchSession" | A senha expirou (validade ~3 min) ou foi digitada errada. O cliente gera uma nova ao reabrir/reconectar. |
| "Tempo de conexão esgotado" | O relay não respondeu. Cheque `https://SEU_RELAY/health`, o serviço `systemd` e o firewall (80/443). |
| Os códigos de segurança **não batem** | **Cancele.** Pode indicar interceptação. Refaça a conexão; se persistir, investigue a rede/relay. |
| Conexão cai sozinha | Instabilidade de rede; o cliente pode reabrir para gerar nova senha. Verifique a banda do VPS em `/health`. |
| Cliente atrás de proxy corporativo restrito | Como o tráfego é `wss` na 443 (igual a HTTPS), passa na maioria dos proxies; se o proxy exigir autenticação explícita, pode ser necessário liberar o domínio do relay. |

---

## Notas de segurança

- A senha de 6 dígitos serve para **encontrar** o par no relay; a segurança real vem do
  **handshake ECDH** (o relay nunca calcula a chave) e da **confirmação do SAS** pelos dois
  usuários (defesa contra interceptação ativa). **Sempre confira o SAS por voz.**
- O relay é **cego**: mesmo você, dono do VPS, só vê tráfego cifrado.
- Acesso é **assistido**: o cliente precisa abrir o programa e ditar a senha a cada sessão.

---

## O que ainda não é automatizado (checklist manual antes do primeiro uso real)

Faça um teste completo entre duas máquinas Windows reais via o relay, validando:
tela ao vivo, mouse, teclado, sincronização de clipboard, envio de arquivo, a
confirmação do SAS e a reconexão após queda. Esses caminhos (captura de tela, injeção de
input, WPF e o discador WebSocket real) não são cobertos pelos testes automatizados.
