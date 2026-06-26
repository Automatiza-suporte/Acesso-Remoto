# Design — Programa de Acesso Remoto (Windows, sobre VPN)

**Data:** 2026-06-26
**Status:** Aprovado para planejamento

## Objetivo

Construir um programa de acesso remoto para dar suporte a clientes: visualizar a
tela da máquina remota ao vivo, controlar mouse e teclado, copiar/colar texto
entre as duas máquinas e transferir arquivos. A conectividade entre as máquinas
é provida por uma **VPN** já existente.

## Contexto e premissas

- **Conectividade:** todas as máquinas estão na mesma rede via VPN. Cada máquina
  tem um IP alcançável. Não há necessidade de servidor de relay nem de atravessar
  NAT/firewall — a VPN resolve isso.
- **Sistemas operacionais:** somente Windows, dos dois lados.
- **Stack:** C# / .NET. Interface gráfica em WPF (ou WinForms).
- **Modelo de acesso:** supervisionado (attended). Ninguém entra sem o cliente
  autorizar na hora, via senha de sessão.
- **Segurança de transporte:** o tráfego trafega dentro do túnel da VPN, portanto
  já vai cifrado. MVP confia na VPN + senha de sessão. Camada AES própria sobre o
  canal fica como melhoria futura.

## Escopo

### Na primeira versão (MVP)
1. Visualização da tela remota ao vivo.
2. Controle de mouse (mover, clicar, arrastar, scroll).
3. Controle de teclado (incluindo modificadores e combinações).
4. Copiar/colar **texto** entre as duas máquinas (sincronização de clipboard).
5. Transferência de arquivos (enviar e receber).

### Fora do MVP (versões futuras)
- Múltiplos monitores (escolher qual tela visualizar).
- Camada de criptografia AES independente da VPN.
- Clipboard de imagens/arquivos.
- Acesso não-supervisionado (agente como serviço do Windows).

## Arquitetura

Uma única solução .NET com três projetos:

- **RemoteAccess.Host** — roda na máquina do cliente (a controlada).
  - Gera a senha de sessão e exibe IP da VPN + senha + status ("aguardando conexão").
  - Aguarda conexão TCP e valida a senha.
  - Captura a tela e transmite os quadros.
  - Injeta mouse/teclado recebidos via SendInput.
  - Sincroniza clipboard e recebe/envia arquivos.

- **RemoteAccess.Viewer** — roda na máquina do operador (a controladora).
  - Tela de conexão: digitar IP + senha.
  - Exibe a tela remota ao vivo (bitmap escalado para a janela).
  - Captura mouse/teclado locais (quando a janela tem foco) e envia ao Host.
  - Sincroniza clipboard e tem a interface de transferência de arquivos.

- **RemoteAccess.Common** — biblioteca compartilhada.
  - Definição do protocolo, tipos de mensagem, serialização/emolduramento.
  - Utilitários puros (tiling, fatiamento de arquivos + checksum, conversão de
    coordenadas, proteção anti-eco do clipboard).

### Fluxo de conexão
1. Cliente abre o **Host** → aparece IP da VPN + senha aleatória + "aguardando conexão".
2. Cliente passa IP + senha ao operador. Operador abre o **Viewer** e digita os dois.
3. Viewer conecta por TCP → envia `AuthRequest` com a senha → Host valida.
4. Validou: `AuthResult(ok)` → `ScreenInfo` → Host inicia o streaming de tela.
   Operador controla mouse/teclado, copia/cola e transfere arquivos.
5. Qualquer lado pode encerrar a sessão a qualquer momento.

## Protocolo

**Transporte:** TCP direto sobre a VPN, porta fixa configurável (padrão sugerido: 7890).

**Emolduramento das mensagens:** `[4 bytes: tamanho][1 byte: tipo][payload]`.

**Tipos de mensagem:**

| Direção | Mensagem | Conteúdo |
|---|---|---|
| Viewer → Host | `AuthRequest` | senha de sessão |
| Host → Viewer | `AuthResult` | ok / falha |
| Host → Viewer | `ScreenInfo` | largura, altura da tela |
| Host → Viewer | `FrameTile` | retângulo da região + imagem comprimida (JPEG) |
| Viewer → Host | `MouseInput` | posição, estado dos botões, scroll |
| Viewer → Host | `KeyInput` | tecla virtual, pressionar/soltar |
| ambos | `ClipboardUpdate` | texto |
| ambos | `FileOffer` | nome, tamanho |
| ambos | `FileChunk` | sequência, bytes (~64 KB) |
| ambos | `FileEnd` | checksum |
| ambos | `Heartbeat` | ping de keep-alive |
| ambos | `Disconnect` | encerrar a sessão |

**Handshake:**
1. Viewer abre conexão TCP com `IP:porta` do Host.
2. Viewer envia `AuthRequest` com a senha.
3. Host compara com a senha gerada. Se errar, `AuthResult(falha)` e fecha, com
   limite de tentativas (anti-força-bruta).
4. Se acertar: `AuthResult(ok)` → `ScreenInfo` → começa o streaming de quadros.

## Streaming de tela

**Captura (Host):**
- **DXGI Desktop Duplication API** como caminho principal: eficiente (GPU, pouco
  CPU) e entrega os "dirty rects" (regiões que mudaram).
- **Fallback GDI BitBlt** quando a DXGI não estiver disponível (algumas VMs/sessões RDP).

**Transmissão (só o que muda):**
1. Ao conectar, envia um quadro completo (tela inteira em JPEG) como base.
2. A cada ciclo, as regiões alteradas são divididas em **tiles** (ex. 256×256),
   cada tile alterado é comprimido em JPEG e enviado como `FrameTile`.
3. O Viewer mantém o bitmap completo e cola os tiles recebidos por cima.

**Controle de fluxo:**
- Taxa de quadros limitada (15–30 fps) e adaptativa: rede lenta → reduz
  frequência/qualidade em vez de acumular atraso.
- Qualidade JPEG ajustável (padrão ~75).

**Renderização (Viewer):**
- Exibe o bitmap escalado ao tamanho da janela.
- Faz a conversão de coordenadas (posição na janela → posição real na tela remota).

## Controle de mouse e teclado

- O Viewer captura eventos locais enquanto a janela remota está em foco e os envia.
- O Host reproduz via **SendInput**:
  - **Mouse:** posicionamento absoluto escalado para a resolução real, cliques,
    arrastar e scroll.
  - **Teclado:** pressionar/soltar, modificadores (Ctrl/Alt/Shift) e combinações.

## Área de transferência (clipboard)

- Os dois lados escutam mudanças via `AddClipboardFormatListener`.
- Mudou o texto de um lado → envia `ClipboardUpdate`; o outro atualiza o seu clipboard.
- MVP: somente texto.
- Proteção anti-eco: não reenviar o que acabou de chegar (evita loop).

## Transferência de arquivos

- Interface no Viewer para enviar um arquivo à máquina remota e receber um de lá.
- Protocolo em pedaços: `FileOffer` → `FileChunk` (~64 KB) → `FileEnd` (checksum).
- Barra de progresso. Usa a mesma conexão TCP, intercalando com os quadros de tela;
  blocos pequenos mantêm a tela fluida durante a transferência.
- Verificação de integridade ao final; em caso de falha, avisa, limpa o arquivo
  parcial e permite reenviar.

## Tratamento de erros

- **Conexão:** IP inacessível → erro claro no Viewer. Senha errada → `AuthResult(falha)`
  com limite de tentativas.
- **Queda:** `Heartbeat` periódico detecta quedas. Ao cair, os dois lados voltam ao
  estado inicial — Host gera nova senha e volta a aguardar; Viewer volta à tela de conexão.
- **Captura:** DXGI perdida (mudança de resolução, troca de sessão) → reinicializa e
  envia quadro completo novo; se a DXGI falhar de vez, cai para GDI.
- **Arquivos:** checksum não bate → avisa, limpa parcial, permite reenviar.
- **Concorrência:** threads separadas para receber, capturar e enviar, com filas
  limitadas para evitar estouro de memória por consumidor lento.
- **Logs:** arquivo de log simples nos dois lados para diagnóstico em campo.

## Estratégia de testes

- **Testes unitários** (`RemoteAccess.Common`, lógica pura, TDD):
  emolduramento/desmonte de mensagens (round-trip encode→decode), divisão em tiles,
  fatiamento/remontagem de arquivos + checksum, proteção anti-eco do clipboard,
  matemática de conversão de coordenadas.
- **Teste de integração em loopback:** Host e Viewer em `localhost` executando uma
  sessão roteirizada (conectar, autenticar, enviar quadro conhecido, enviar input,
  transferir arquivo) e verificando os resultados.
- **Plano de teste manual** (checklist) para as partes dependentes de hardware/SO:
  captura de tela real, SendInput real e sessão completa entre duas máquinas pela VPN.
