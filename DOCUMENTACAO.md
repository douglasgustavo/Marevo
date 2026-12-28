# Marevo — documentação para quem for continuar

Para uso do programa, atalhos e limites, veja [README.md](README.md). Para o que mudou em cada versão, [CHANGELOG.md](CHANGELOG.md).

## O que é

Navegador leve para Windows, com aparência inspirada no Safari/macOS, sem conta online. C# com .NET 10 e WPF; as páginas são desenhadas pelo WebView2 (Chromium do sistema). A interface e os textos são em português do Brasil; o código usa nomes em inglês e comentários em português.

## Compilar, testar e lançar

| Para | Comando |
| --- | --- |
| Compilar uma cópia de teste | `dotnet build -c Dist` → `bin\Dist\net10.0-windows10.0.19041.0\Marevo.exe` |
| Lançar versão nova | escrever a entrada no `CHANGELOG.md` e rodar `pwsh tools\release.ps1` |
| Recompilar sem mudar o número | `pwsh tools\release.ps1 -Same` |

Precisa do SDK do .NET 10. O instalador sai em `instalador\Marevo.exe`; ele é compilado em modo Release com o .NET incluído, por isso os arquivos instalados não são idênticos byte a byte aos de `dist`.

**Testar sem mexer no navegador instalado:** defina a variável de ambiente `MAREVO_DATA` com uma pasta vazia e abra o executável de teste. A cópia instalada em `C:\Program Files\Marevo` é a do dono: não feche nem controle.

Não há testes automatizados. A conferência é feita abrindo a cópia isolada, acionando os controles pela automação de interface do Windows (UI Automation) e fotografando a tela.

**Medir consumo:** contador `\GPU Engine(*engtype_3D)\Utilization Percentage`, somado por processo, e tempo de processador dos processos da cópia de teste. A janela precisa estar na frente; em segundo plano as animações param e o número sai menor que o real.

## Onde está cada coisa

### Janela e abas (raiz)
| Arquivo | Papel |
| --- | --- |
| `App.xaml`, `App.xaml.cs` | Início e estilos dos controles (o realce sob o mouse é liso e discreto: o dono não gostou do vidro com brilho) |
| `BrowserWindow.cs` | Janela, abas e grupos |
| `BrowserWindow.Chrome.cs` / `.Toolbar.cs` | Barra de ferramentas e personalização |
| `BrowserWindow.Drag.cs` / `.Move.cs` | Arrastar abas, inclusive entre janelas |
| `BrowserWindow.Glass.cs` | Vidro e transparência |
| `BrowserWindow.Monitor.cs` | Aba do monitor, faixa flutuante, cabeçalho das telas nativas |
| `BrowserWindow.Overview.cs` / `.Panels.cs` / `.Extras.cs` | Visão geral, painéis e menus, senhas |
| `BrowserTab.cs`, `BrowserTab.Errors.cs` | Uma aba (web ou nativa) e telas de erro |
| `SettingsWindow.cs` | `SettingsView`: os Ajustes, inclusive Desempenho, Notícias e Sobre |

### Lógica (`Core`)
`AdBlocker` (filtros), `Data` (tudo que é salvo), `Engine` (WebView2 e endereços internos `xbrowser://`), `Monitor`, `Reader`, `Sensors`, `Pdh`, `Energy`, `Displays`, `Machine`, `Recorder`, `Traffic`, `Wireless`, `Windows` (monitor), `News` (RSS e Open-Meteo), `Vault`, `Hello`, `Transfer` (senhas), `ChromeStore`, `Icons`, `Shield`, `SingleInstance`.

### Telas (`UI`)
| Arquivo | Papel |
| --- | --- |
| `MonitorView`, `Screens`, `Parts`, `ThisPc` | Telas do monitor |
| `Gauges` | Cores (`Hue`), medidores e colunas |
| `Charts`, `Paint` | Gráficos; `Paint.Series` desenha os tipos área, linha, barras e pontos |
| `Motion` | Animações e peças animadas (anéis, ventoinhas, barras) |
| `Glow` | Fundo colorido animado |
| `Headed` | Abas de texto e títulos das telas nativas |
| `DownloadsView` | Tela de downloads |
| `Theme`, `Ui`, `Alert` | Tema claro/escuro, ícones e controles |
| `Glass`, `GlassEffect` | Lente do vidro (shader em `tools\glass.hlsl`) |

### Outros
- `Assets`: página inicial (`start.html`), erros, leitor, preenchimento de senha e bloqueio no YouTube.
- `tools\installer`: instalador (.NET Framework 4.8). `tools\sensors`: serviço opcional de sensores.

## Regras de projeto (pedidas pelo dono)

- O navegador nunca pode pesar no computador: usar o menor processador e placa de vídeo possível e não redesenhar o que não muda.
- Animações naturais, com começo e fim suaves.
- Visual próprio, com vidro; cores fortes (inspiradas em Pantone, sem usar nomes da marca). Ícones de traço firme.
- Telas do navegador no desenho do medidor: abas de texto no topo, títulos soltos em maiúsculas, poucas bordas, sem cartões muito arredondados nem fundo colorido em título.
- Todo medidor tem rótulo; o que só mostra valor não é clicável.
- Todas as telas do sistema com a mesma transparência.
- O monitor só lê; não controla ventoinhas, luzes nem frequências. Só Windows.

## Como algumas coisas funcionam

- **Telas nativas** (monitor, Ajustes, Downloads) são abas sem WebView. Elas entregam o cabeçalho por `IHeaded`, que vai para o lugar da barra de favoritos.
- **Monitor sem páginas:** o WebView2 desliga quando só há telas nativas; toda consulta ao motor precisa tolerar a falha.
- **Gráficos de linha:** o deslizar é linear e contínuo (pedido do dono); não encurtar para economizar.
- **Animações:** `Motion.Go` não anima se o valor não mudou ou a janela está atrás; `Flow` não desliza dados planos; `Glow` e o RGB são camadas separadas para a placa de vídeo só girar ou mover uma imagem.
- **Transparência:** acrílico do Windows (DWM). Em janela sem foco o Windows deixa sólido; `PrintWindow` não mostra a transparência em capturas (use cópia da tela).
- **Versão:** `<Version>` no `Marevo.csproj`, mostrada como `maior.menor` com duas casas.

## Dependências e serviços externos

A lista completa, com licenças, está em **Ajustes › Sobre** (`About()` em `SettingsWindow.cs`). Ao usar algo novo de fora, acrescente lá. Único pacote NuGet do navegador: `Microsoft.Web.WebView2`. Os filtros de anúncios são baixados em tempo de execução, não vão no instalador.

## O que falta ou não foi conferido

- Download em andamento na tela de Downloads nova.
- Modo claro depois dos rótulos em maiúsculas e do novo arco-íris das ventoinhas.
- Sensores testados só em uma placa ASUS TUF GAMING X570-PLUS; notebooks e outras marcas, não.
- Instalação "Só para mim" e botão direito nas telas do monitor com o mouse.
- A Open-Meteo é gratuita só para uso não comercial: rever antes de distribuir ou vender.
- A animação do painel e das ventoinhas ainda é o maior gasto de placa de vídeo; reduzir mais exige menos quadros ou menos animação.
- Three.js foi cogitado para as animações e não foi usado: serve a páginas web em 3D, não às telas em WPF.

## Notas (1.08 e 1.09)

- **Cores que mudam com o tema** (`Hue`): nunca ponha o pincel original em `Resources`. O WPF trava (só leitura) o pincel usado por estilos, e a próxima troca de tema quebra no meio. Use cópia (`CloneCurrentValue`), como em `MonitorView.Tint`.
- **Modo Privacidade por aba** (`BrowserWindow.Shield.cs`, `Core/Shield.cs`): o Windows só esconde janelas inteiras, então a janela some das capturas enquanto a aba protegida está à vista. Fora de vista, a aba não mostra título, ícone nem miniatura.

## Notas (1.10): privacidade

- Opções que o motor só lê ao começar ficam em `Core/Privacy.cs`. O DNS criptografado é escrito em `engine/EBWebView/Local State` (`dns_over_https`); os argumentos `DnsOverHttps` de linha de comando não funcionam no motor atual. Para o WebRTC, o argumento que funciona é `--webrtc-ip-handling-policy` (o `--force-…` não). Cookies de terceiros: `--test-third-party-cookie-phaseout`.
- Conferido em 28/12/2026 com um site local: DNT/GPC, cookie de terceiro, WebRTC, impressão digital e histórico da aba protegida. DNS conferido em one.one.one.one/help; só HTTPS em neverssl.com.

## Notas (1.12)

- O dono não quer transparência simulada: não copie a página para trás da barra nem da barra lateral (custa desempenho e não é natural).
- Passar a página por baixo da barra de verdade exigiria `WebView2CompositionControl`, mais pesado. Não foi feito nem medido.
- Com abas compactas a aba ativa é o campo de endereço: o menu da aba (`TabMenu`) precisa estar nele também.

## Página por baixo da barra: tentada e retirada (1.14 a 1.16)

O dono pediu o efeito e depois pediu para tirar. O WebView2 não tem o inset de conteúdo do Safari: para a página passar sob a barra é preciso `WebView2CompositionControl` (mais placa de vídeo, até parada) e mexer no CSS do site, o que sobrepôs cabeçalho e categorias no YouTube. Não refazer sem pedido dele. Da 1.14 ficou `PaperAsync` (fundo branco em página sem cor própria).


## 1.17: o nome passou a ser Marevo

Repositório: https://github.com/douglasgustavo/Marevo (público, MIT). O aviso de versão nova (`Core/NewVersion.cs`) lê a última *Release*; a marca da versão precisa ser `vN.NN`.

Continuam de propósito com o nome antigo, para a atualização não perder nada: a pasta `%LOCALAPPDATA%\XBrowser` de quem já usava, os nomes `XBrowser` (em RegisteredApplications) e `XBrowserHTML` no Registro (a chave de desinstalação já é `Marevo`), o serviço e a pasta dos sensores (`XBrowserSensores`), o grupo de regras do firewall, os endereços internos `xbrowser://` e `xbrowser.start` e a marca do portátil.

### Atualização automática (1.19)

`tools/release.ps1` termina em `tools/sign.ps1`, que gera o `.sig` de `instalador/Marevo.exe` e, em `instalador/transicao/`, uma cópia `Instalar-Marevo-N.NN.exe` com o `.sig` (o 1.22 só procura esse nome). **A Release precisa levar os quatro arquivos**; sem o `.sig` o navegador só avisa. A chave privada fica em `%USERPROFILE%\.marevo\chave-de-assinatura.bin`, cifrada com a conta do Windows, fora do repositório: se ela se perder, as cópias já instaladas não aceitam mais versões novas (é preciso publicar outra chave em `Core/Signature.cs` e instalar à mão).
Cópia da chave protegida por senha: `pwsh tools\key_backup.ps1` (e `-Restore` para trazer de volta).

### Microsoft Store

`pwsh tools\make_msix.ps1` gera o MSIX (a Store assina). Na versão da Store a verificação de versão fica desligada, não há serviço de sensores nem instalador. A política de privacidade é `PRIVACIDADE.md`.

## Idiomas

O código continua escrito em português. `Core/Loc.cs` traduz no momento em que o texto vai para a tela, usando `Assets/idiomas.tsv` (colunas separadas por tab: pt, en, es, fr, de, it, zh; `{0}` marca a parte que muda). **Frase nova de tela precisa de uma linha nesse arquivo**, senão aparece em português. Texto que não passa pelo WPF (páginas, barra de endereço, filtros de arquivo, `ToUpper()`) precisa chamar `Loc.T`. O instalador usa o mesmo dicionário; `MAREVO_LANG` força o idioma dele em testes.

Frase montada com pedaços variáveis usa `Loc.F("modelo {0}", valor)`, e o modelo vai para o dicionário (evite modelos genéricos como `{0} de {1}`, que casam com outras frases). Números e datas saem com `Loc.Culture`.
