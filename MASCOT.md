# Apricotan: modo Mascote do SideMon

Fork do [SideMon](https://github.com/konguspng/sidemon) (GPL-3.0) com um widget de desktop:
uma fada que mostra as cotas de **Codex**, **Claude Code** e **Gemini (agy)**.
A barra lateral original continua disponível e é o modo padrão.

## Como funciona

- **Uma coleta só.** O mascote lê o `UsageRegistry` do SideMon (`UsageModel.cs`), o mesmo
  objeto estático que alimenta a barra: snapshots, horários de reset, `LastGoodAt`, status de
  erro e cache em disco. Não há segundo coletor, scraping nem cópia de tokens.
- **Mesmos intervalos.** O mascote só chama `UsageRegistry.PollIfDue`, que respeita o piso entre
  consultas, o back-off, o `Retry-After` e a regra de uma consulta por vez por provedor. Só
  provedores marcados em *Configurações › AI CLI Usage* são consultados. A única mudança no
  registro para o mascote foi um acessor de leitura, `IsFetching(id)`, para a pose "atualizando".
- **Piso de 15 min** (`UsageRegistry.MinInterval`, era 5 min). Depois de uma leitura boa, nem as
  reconsultas automáticas passam por cima dele: arquivo de credencial alterado (o Claude Code
  reescreve `~/.claude.json` o tempo todo), retomada de energia, desbloqueio e barra mostrada.
  Continuam imediatos: login em andamento, caminho alterado nas configurações e as novas tentativas
  rápidas enquanto ainda não há leitura nenhuma. O fallback por mensagem do Claude também passou
  para 15 min.
- **Trocar de modo** só oculta ou mostra janelas no mesmo processo: sem novo login e sem consulta
  extra (a nova consulta forçada que `AppBarShow` fazia é suprimida nessa troca).
- **Sem drivers nem administrador.** O manifesto é `asInvoker`: o modo Mascote abre como usuário
  comum, sem UAC e sem oferecer o driver de sensores (PawnIO). O modo barra lateral precisa de
  administrador para os sensores e se reabre elevado (um pedido do UAC, como antes). Se o UAC for
  cancelado, a barra roda assim mesmo, com menos sensores. Trocar do mascote para a barra reabre o
  app elevado.
- **Windows bloqueado.** O mascote para de consultar ao bloquear e retoma ao desbloquear; um
  provedor só é consultado na hora se já estiver vencido.

## Usar

| Ação | Onde |
|---|---|
| Ligar/desligar o modo Mascote | ícone da bandeja › **Modo Mascote** |
| Sempre no topo (desligado por padrão) | bandeja › **Mascote sempre no topo**, ou botão direito na personagem |
| Abrir/fechar o balão | clique na personagem (ou no ✕ do balão) |
| Mover | arraste a personagem ou o cabeçalho do balão |
| Voltar à barra | botão direito na personagem › **Voltar para a barra lateral** |

- Posição inicial: canto inferior direito, acima da barra de tarefas. A posição é salva em pixels
  físicos (`MascotX`/`MascotY` em `settings.json`). Se o monitor mudar (desconectar, resolução,
  escala), a janela volta para dentro da área visível do monitor mais próximo.
- Cada provedor mostra barras de **5h**, **Semana** (e **Mês**, se houver) só quando o provedor
  retorna essas janelas, com percentual usado e horário de reset. Nenhum contador é inventado.
- Cores: verde < 60%, amarelo 60–79%, vermelho ≥ 80%. O limiar do alerta é `MascotAlertPercent`
  (padrão 80) em `settings.json`.
- Falha numa consulta: a última leitura fica esmaecida, com **Desatualizado · HH:mm** (hora da
  leitura) e o motivo. Sem leitura nenhuma: **Indisponível** e o motivo, nunca `0%`.
- Poses: `updating` (consulta em andamento) > `near_limit` (alguma barra ≥ limiar) > `error`
  (erro, login ausente ou expirado, 429) > `neutral`.

## Sprites

Pasta `SidebarDiagnostics/Mascot/sprites/` (copiada para `<exe>\Mascot\sprites\`), ou
`%LOCALAPPDATA%\SideMon\mascot\`, que tem prioridade e sobrevive a atualizações:

`neutral.png` · `updating.png` · `near_limit.png` · `error.png` (personagem de corpo inteiro, balão
fechado; só `neutral.png` é obrigatório, as outras poses caem nele, e alerta/falha ganham um selo)

`bust_operational.png` · `bust_warning.png` · `bust_outage.png` (opcionais: busto apoiado na borda
de cima do balão aberto, por estado; com eles o corpo inteiro some enquanto o balão está aberto,
sem eles vale o layout clássico com a personagem ao lado). A busca é por pasta: o que estiver em
`%LOCALAPPDATA%\SideMon\mascot\` vence os placeholders embutidos para todas as poses.

Os arquivos no repositório são **placeholders** (fada genérica) gerados por
`tools/make_mascot_placeholders.ps1`. A arte da fada fica só em `%LOCALAPPDATA%\SideMon\mascot\`, fora do git,
gerada por `tools/make_mascot_sprites.ps1 -Source <png/webp transparente> -Out <pasta>`, que apara, limpa a
franja de alpha e cria as 4 poses com selos de estado sobre a mesma arte. Troque-os
pela arte recortada (PNG transparente, ~3:4, personagem na borda inferior) e use botão direito ›
**Recarregar sprites**. Nenhuma lógica depende dos arquivos. Detalhes em
`SidebarDiagnostics/Mascot/sprites/README.md`.

## Compilar e rodar

Requer o .NET 8 SDK (`winget install Microsoft.DotNet.SDK.8`).

```powershell
.\build.cmd Release
```

```powershell
.\SidebarDiagnostics\bin\Release\net8.0-windows10.0.19041.0\win-x64\SideMon.exe
```

- No modo barra lateral o app pede administrador (sensores); no modo Mascote, não.
  `--no-elevate` mantém a barra sem elevação (diagnóstico).
- A tarefa de inicialização com o Windows só é recriada por um processo elevado.
- Demo com dados fictícios (cotas diferentes, alerta, leitura desatualizada e dado ausente; o
  cenário muda a cada 8 s), sem coleta e sem gravar configurações:

```powershell
.\SidebarDiagnostics\bin\Release\net8.0-windows10.0.19041.0\win-x64\SideMon.exe --mascot-demo
```

- `--mascot-balloon` abre o mascote já com o balão aberto (diagnóstico).
- `SIDEMON_TEST_DIR=<pasta>` isola `settings.json` e o cache numa pasta de teste (recurso do SideMon),
  com trava de instância própria e sem tocar na tarefa de inicialização.
- `SIDEMON_TRACE_POLLS=1` grava em `error.log` uma linha por consulta real (`Usage poll start`), para
  provar que trocar de modo ou reabrir o balão não gera coleta extra.

## Arquivos

| Arquivo | Papel |
|---|---|
| `Mascot/MascotQuota.cs` | ids dos 3 provedores, `IMascotQuotaSource`, fonte real (`RegistryQuotaSource`) e demo |
| `Mascot/MascotViewModel.cs` | escolha das janelas, textos, cores, pose |
| `Mascot/MascotWindow.xaml(.cs)` | janela transparente, balão, clique/arraste, posição e monitor |
| `UsageModel.cs` | + `UsageRegistry.IsFetching` |
| `Settings.cs` | + `MascotMode`, `MascotAlwaysTop`, `MascotX/Y`, `MascotAlertPercent` |
| `App.xaml(.cs)`, `Sidebar.xaml.cs` | itens da bandeja, troca de modo, demo, barra oculta no modo Mascote |
| `Windows.cs` | correção: barra oculta na inicialização não reserva mais espaço de AppBar |
