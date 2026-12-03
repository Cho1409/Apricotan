# Sprites do Mascote

Quatro PNGs transparentes, um por pose. Os arquivos atuais são PLACEHOLDERS desenhados por
`tools/make_mascot_placeholders.ps1`. Troque-os pela arte recortada da personagem, sem tocar no código.

| Arquivo          | Pose                     | Quando aparece                                              |
|------------------|--------------------------|-------------------------------------------------------------|
| `neutral.png`    | neutra                   | nada a avisar                                               |
| `updating.png`   | atualizando              | uma consulta de cotas está rodando (não é "agente trabalhando") |
| `near_limit.png` | perto do limite          | alguma janela exibida ≥ limiar (padrão 80%)                 |
| `error.png`      | erro                     | última consulta de um provedor falhou (erro, login, 429)     |

- Tamanho sugerido: 512×692 px ou proporção parecida (~3:4), personagem encostada na borda inferior.
- Fundo 100% transparente: pixels transparentes deixam o clique passar para a área de trabalho.
- Onde o app procura, nesta ordem:
  1. `%LOCALAPPDATA%\SideMon\mascot\` (sobrevive a atualizações do app)
  2. `<pasta do SideMon.exe>\Mascot\sprites\`
- Sem um arquivo de pose, o app usa `neutral.png`; sem nenhum, mostra um aviso no lugar da personagem.
- Depois de trocar os arquivos, clique com o botão direito na personagem › **Recarregar sprites**.
