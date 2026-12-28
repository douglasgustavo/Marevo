<p align="center"><img src="docs/imagens/banner.png" alt="Marevo: navegador simples, rápido e seguro" width="100%"></p>

<p align="center">
<img alt="Versão 1.20" src="https://img.shields.io/badge/vers%C3%A3o-1.20-0B5F66">
<img alt="Licença MIT" src="https://img.shields.io/badge/licen%C3%A7a-MIT-34E0C8">
<img alt="Feito em C#" src="https://img.shields.io/badge/feito%20em-C%23%20%2F%20.NET%2010-512BD4">
<img alt="Sem conta" src="https://img.shields.io/badge/conta-n%C3%A3o%20precisa-EE4C74">
</p>

<p align="center">
<a href="#instalar"><b>Instalar</b></a> · <a href="#navegar">Navegar</a> · <a href="#privacidade-e-bloqueio">Privacidade</a> · <a href="#deixar-do-seu-jeito">Personalizar</a> · <a href="#monitor-de-atividade">Monitor</a> · <a href="#atalhos">Atalhos</a> · <a href="#para-desenvolver">Desenvolver</a>
</p>

# Marevo

**Navegador simples, rápido e seguro.**

Marevo é um navegador pensado para quem quer abrir a internet sem complicação. A ideia é simples: uma janela limpa, o essencial à mão e nada pedindo a sua atenção à toa. O nome vem de "mar", e o veleiro do ícone resume a proposta: navegar leve.

Ele bloqueia anúncios e rastreadores, deixa você ler artigos sem distrações, organiza as abas em uma visão geral e guarda senhas protegidas no próprio computador. Não pede conta, não exige cadastro e funciona do seu jeito: claro ou escuro, com a cor, o fundo e os botões que você escolher.

Para quem gosta de saber o que acontece por dentro, há um monitor do computador embutido, com temperaturas, ventoinhas, consumo de energia e uso de rede, tudo a um clique da página que você está lendo.

| 🛡️ Bloqueia | 🔒 Protege | 🎨 Se adapta | 📊 Mostra |
| :---: | :---: | :---: | :---: |
| Anúncios, rastreadores e pop-ups | Modo Privacidade e DNS criptografado | Claro, escuro, cores e fundos | Temperaturas, consumo e rede |

![Passeio pelo Marevo: página inicial, visão geral das abas, leitor, bloqueador, personalizar a barra e faixa de desempenho](docs/imagens/passeio.png)

*As imagens são do próprio Marevo, com um perfil de exemplo. Os números do monitor são do computador onde foram feitas.*

**Site:** [douglasgustavo.github.io/Marevo](https://douglasgustavo.github.io/Marevo/)

## Instalar

Precisa de Windows 10 (2004 ou mais novo) ou Windows 11, 64 bits.

1. Baixe **Instalar-Marevo-1.20.exe** na [página de versões](https://github.com/douglasgustavo/Marevo/releases/latest).
2. Abra o arquivo e escolha o tipo de instalação.

| Tipo | Onde fica | Monitor |
| --- | --- | --- |
| Para todos, com leitura completa | Arquivos de Programas; pede administrador | Completo: também processador, placa-mãe, ventoinhas e tensões |
| Só para mim | Pasta do usuário, sem administrador | Básico |
| Portátil | Um executável e a pasta `Dados do Marevo` ao lado | Básico |

O instalador ainda não tem assinatura digital, então o Windows pode avisar que não conhece o autor. Se você baixou daqui e quer continuar, use **Mais informações › Executar assim mesmo**. Não desligue nenhuma proteção do Windows.

O Marevo se atualiza sozinho: baixa a versão nova, confere a assinatura do projeto e instala quando você escolhe **Reiniciar para Atualizar** no menu ⋯ (na instalação só para você, também ao fechar; na instalação para todos, o Windows pede permissão). Dá para desligar em **Ajustes › Sobre**.

## Navegar

| **Página inicial** | **No modo escuro** |
| --- | --- |
| ![Favoritos, relatório de privacidade, tempo e resumo do computador](docs/imagens/inicio.png) | ![Página inicial no modo escuro](docs/imagens/inicio-escuro.png) |

| **Visão geral das abas** | **Abas separadas ou compactas** |
| --- | --- |
| ![Miniaturas de todas as abas](docs/imagens/visao-geral.png) | ![Várias abas abertas](docs/imagens/abas.png) |

| **Leitor** | **Barra lateral** |
| --- | --- |
| ![Artigo sem menus nem anúncios](docs/imagens/leitor.png) | ![Favoritos, lista de leitura, histórico e grupos de abas](docs/imagens/barra-lateral.png) |

| **Buscar na página** | **Menu principal** |
| --- | --- |
| ![Resultados marcados e contados](docs/imagens/busca.png) | ![Menu com os comandos e atalhos](docs/imagens/menu.png) |

Também: várias janelas, arrastar abas entre janelas, grupos de abas, perfis, janela privada, downloads, importação e exportação de dados, preenchimento e senhas com o Windows Hello, e **extensões da Chrome Web Store**.

## Privacidade e bloqueio

| **Proteções de cada site** | **Ajustes de privacidade** |
| --- | --- |
| ![Itens bloqueados na página e permissões do site](docs/imagens/bloqueador.png) | ![Modo Privacidade, rastreamento, DNS e bloqueador](docs/imagens/ajustes-privacidade.png) |

- Bloqueador de anúncios, rastreadores e pop-ups, inclusive anúncios do YouTube.
- **Modo Privacidade**: as janelas, ou só uma aba, somem de prints, gravações e compartilhamentos de tela. Não protege contra foto da tela, e listas que a página abre fora da janela podem aparecer.
- DNS criptografado à escolha, somente HTTPS, bloqueio de cookies de terceiros, WebRTC sem revelar o endereço de rede e proteção contra impressão digital (opções nos Ajustes).

## Deixar do seu jeito

| **Barra de ferramentas** | **Aparência** |
| --- | --- |
| ![Janela para arrastar os botões da barra](docs/imagens/personalizar.png) | ![Tema, cor de destaque, fundo e itens da página inicial](docs/imagens/ajustes-aparencia.png) |

Claro, escuro ou automático; cor de destaque; fundos para a página inicial; botões da janela à direita ou à esquerda.

## Monitor de Atividade

![Monitor: painel, temperaturas e energia](docs/imagens/monitor.png)

| Temperaturas e ventoinhas | Painel ao vivo |
| --- | --- |
| ![Ventoinhas girando conforme a rotação medida](docs/imagens/ventoinhas.png) | ![Uso de cada núcleo, placa de vídeo e memória mudando ao vivo](docs/imagens/painel-ao-vivo.png) |

- **Painel**: núcleos, placa de vídeo, memória, rede, disco e energia, com os processos do navegador.
- **Gráficos**: os históricos juntos e a lista de processos.
- **Peças**: frequência, uso, consumo, tensão e temperatura; saúde e vida restante dos discos; baterias.
- **Temperaturas**: peças, ventoinhas (com nome e cor à escolha) e espaço nos discos.
- **Energia**: watts, kWh e custo de cada parte. O processador é medido; o restante é calculado, e a tela diz qual é qual.
- **Rede**: internet usada por programa em até 30 dias, conexões de agora e bloqueio pelo Firewall.
- **Histórico** (opcional, só neste computador), **Manutenção** e **Este PC**.

O monitor só lê: não controla ventoinhas, luzes nem frequências.

![Faixa pequena de desempenho flutuando sobre um mapa](docs/imagens/faixa-desempenho.png)

*A faixa de desempenho fica sobre a página, inclusive com vídeo em tela cheia.*

<details>
<summary>Mais telas do monitor</summary>

| **Painel** | **Temperaturas** |
| --- | --- |
| ![Painel do monitor](docs/imagens/monitor-painel.png) | ![Temperaturas e ventoinhas](docs/imagens/monitor-temperaturas.png) |

![Consumo agora e gasto de cada parte](docs/imagens/monitor-energia.png)

</details>

### Leitor de sensores

Serviço opcional (`tools\sensors`), instalado só na opção completa. Usa o que o fabricante já publica no firmware, sem driver próprio: placas ASUS com chip Nuvoton, placas Gigabyte, e notebooks ASUS, Lenovo, Dell e Alienware, HP, OMEN e Victus, Acer, MSI e Gigabyte. Em outros, tenta as zonas térmicas do ACPI. **Só a placa ASUS TUF GAMING X570-PLUS foi testada**; as outras seguem a documentação e podem não responder em todos os modelos. Placas de mesa MSI e ASRock exigiriam um driver de terceiros.

## Atalhos

| Ação | Atalho |
| --- | --- |
| Nova aba / fechar / reabrir | Ctrl+T / Ctrl+W / Ctrl+Shift+T |
| Nova janela / privada | Ctrl+N / Ctrl+Shift+N |
| Endereço | Ctrl+L |
| Visão geral das abas | Ctrl+\ |
| Mover aba para outra janela | Arrastar a aba para fora da barra, ou até a barra de outra janela (Esc cancela) |
| Leitor | Ctrl+Shift+R |
| Favorito / lista de leitura | Ctrl+D / Ctrl+Shift+D |
| Barra lateral / histórico | Ctrl+Shift+L / Ctrl+H |
| Buscar na página | Ctrl+F |
| Ajustes | Ctrl+, |
| Monitor de Atividade | Shift+Esc |

Para mover ou remover botões: menu **Mais › Personalizar Barra de Ferramentas**.

## Limites

- Recursos ligados à Apple (iCloud, Apple Pay, Handoff) não existem.
- O bloqueio de anúncios do YouTube depende do formato atual do site e pode precisar de ajuste (`Assets\youtube.js`).
- O bloqueador aceita o subconjunto comum da sintaxe do EasyList, inclusive expressões regulares e regras de pop-up; scriptlets e seletores procedurais são ignorados.
- Extensões: só Manifest V3, e funções que dependem das abas do Chrome podem não funcionar.
- A página começa abaixo da barra: não há o desfoque do conteúdo atrás dela, como no Safari. Menus e painéis são opacos.
- F11 é tela cheia; o botão de maximizar respeita a barra de tarefas. Com os botões à direita, a ordem é a do Windows.
- As telas de erro são próprias (`Assets\error.js`). O aviso de site perigoso do SmartScreen continua sendo o da Microsoft.

As listas de filtros (EasyList, EasyPrivacy, EasyList Portuguese uBlock Origin e HaGeZi Light) são baixadas na primeira execução, cada uma sob a própria licença.

## Dados

Tudo fica em `%LOCALAPPDATA%\Marevo` (quem usava o nome antigo, XBrowser, continua na pasta antiga). As senhas são cifradas com a sua conta do Windows. O CSV exportado não é cifrado. Ver, copiar, apagar, exportar e preencher senhas pede o Windows Hello; se ele não estiver configurado no Windows, não há essa confirmação.

## Para desenvolver

C#, .NET 10 e WPF. Precisa do .NET 10 SDK e do WebView2 Runtime. Histórico em [CHANGELOG.md](CHANGELOG.md); arquitetura em [DOCUMENTACAO.md](DOCUMENTACAO.md).

### Compilar

```powershell
dotnet publish -c Release -o dist
```

O programa é `dist\Marevo.exe`. Requer o .NET 10 Desktop Runtime e o WebView2 Runtime.

### Gerar o instalador

```powershell
pwsh tools\make_installer.ps1
```

Gera `instalador\Instalar Marevo.exe`, com o .NET incluído (Windows 10 2004 ou mais novo, 64 bits). A pessoa escolhe:

| Tipo | Onde fica | Monitor |
| --- | --- | --- |
| Para todos, com leitura completa | Arquivos de Programas; pede administrador | Completo: também processador, placa-mãe, ventoinhas e tensões |
| Só para mim | Pasta do usuário, sem administrador | Básico |
| Portátil | Um executável e a pasta `Dados do Marevo` ao lado | Básico |

Os dados de cada pessoa ficam sempre na pasta dela. Linha de comando: `--silent` com `--all` ou `--portable`, `--folder <pasta>`, `--no-desktop`, `--remove` e `--remove-all`. A versão vem do `Marevo.csproj`. Para lançar uma versão nova, escreva a entrada em [CHANGELOG.md](CHANGELOG.md) e rode `pwsh tools\release.ps1`. Quem for continuar o desenvolvimento começa por [DOCUMENTACAO.md](DOCUMENTACAO.md).

## Créditos

A leitura de sensores de notebooks teve como referência os projetos G-Helper, OmenHwCtl e Lenovo Legion Toolkit.

## Licença

[MIT](LICENSE).
