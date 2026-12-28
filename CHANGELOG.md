# Histórico de versões

A versão tem duas partes (`1.01`, `1.02`, …) e sobe 0.01 a cada lançamento com `tools\release.ps1`. Escreva a entrada nova aqui **antes** de lançar.

## 1.23 — 28/12/2026

- Corrigido o download que ficava parado em 100%: programas sem assinatura digital ficam retidos pelo motor até você escolher. Agora o aviso aparece (botão direito no arquivo › Manter ou Excluir) e o Marevo mostra "Aguardando sua confirmação".
- Arrastar para o botão + abre uma nova aba: texto é pesquisado na ferramenta escolhida; links, imagens e arquivos abrem direto.
- Ferramenta de busca personalizada em Ajustes › Busca, com %s no lugar do que se procura.
- Instalador: opções para o menu Iniciar e para fixar na barra de tarefas (o Windows pede sua confirmação).
- Idiomas: inglês, espanhol, francês, alemão, italiano e chinês simplificado, além do português. Segue o Windows e muda em Ajustes › Geral.
- O instalador passa a se chamar Marevo.exe, sem número de versão.

## 1.22 — 28/12/2026

- Corrigida a atualização automática: o Marevo não reconhecia a própria instalação e nunca baixava a versão nova. Quem está na 1.19, 1.20 ou 1.21 precisa rodar este instalador uma vez; daí em diante a atualização é automática.
- Em Ajustes › Sobre, o botão vira "Atualizar agora" quando há versão nova: baixa, confere e reinicia.
- O aviso de versão nova ficou curto e não parece mais cortado.

## 1.21 — 28/12/2026

- A aba privada (Modo Privacidade nesta aba) usa os logins e cookies que você já tem, mas não grava nada: nem histórico, nem senhas, nem cookies novos, e não volta ao reabrir o navegador. Ao ligar ou desligar, a página é recarregada.
- Como na janela privada, as extensões não funcionam nem leem as páginas na aba privada.

## 1.20 — 28/12/2026

- Primeira versão entregue pela atualização automática.

## 1.19 — 28/12/2026

- Atualização automática: o Marevo instalado baixa a versão nova, confere a assinatura e instala ao reiniciar pelo menu ⋯ (na instalação só para você, também ao fechar). Dá para desligar em Ajustes › Sobre.

## 1.18 — 28/12/2026

- Créditos revistos na tela Sobre.

## 1.17 — 28/12/2026

- O XBrowser agora se chama Marevo, com ícone novo: um veleiro, sem moldura.
- A instalação nova atualiza a antiga: favoritos, senhas e ajustes continuam na mesma pasta.
- Licença MIT e página do repositório com imagens e animações.
- Aviso de versão nova, consultando as versões publicadas no GitHub (pode ser desligado em Ajustes › Sobre).

## 1.16 — 28/12/2026

- Retirado o desfoque da página por baixo da barra (entrou na 1.14 e 1.15): a página volta a começar abaixo da barra, sem o gasto extra de placa de vídeo e sem mexer nos sites.
- Continuam as correções: fundo branco em página sem cor própria no modo escuro, painel de downloads e menus opacos.

## 1.15 — 28/12/2026

- O desfoque da barra passou a aparecer também em sites com cabeçalho preso, como o YouTube: o cabeçalho fica logo abaixo da barra e o conteúdo rola por trás dela. O vidro segue o do YouTube (mesmo desfoque, um pouco mais transparente).
- Menus e painéis flutuantes ficaram opacos.

## 1.14 — 28/12/2026

- A página passa desfocada por baixo da barra quando rola (em sites sem cabeçalho preso no topo). Pode ser desligado em Ajustes, Aparência.
- No modo escuro, página sem cor de fundo própria deixou de aparecer com texto preto sobre fundo escuro.
- O painel de downloads voltou a mostrar o botão "Ver todos os downloads" e a atualizar até o fim.

## 1.13 — 28/12/2026

- “Modo Privacidade Nesta Aba” fica junto de “Personalizar Barra de Ferramentas”, no menu ⋯ e no botão direito sobre a barra.

## 1.12 — 28/12/2026

- Saiu a transparência simulada: a página não é mais copiada, espelhada e desfocada atrás da barra e da barra lateral.
- Com abas compactas, o botão direito no endereço abre o menu da aba, incluindo “Modo Privacidade Nesta Aba”. A opção também está no menu ⋯.

## 1.11 — 28/12/2026

- Apresentação na primeira instalação: aparência, cor, buscador, privacidade, DNS e importação de favoritos. Pode ser revista em Ajustes, Sobre.

## 1.10 — 28/12/2026

Novas opções em Ajustes, Privacidade:

- Sinal “não me rastreie” (DNT e Global Privacy Control), ligado por padrão.
- DNS criptografado: Cloudflare, Google, Quad9 ou AdGuard.
- Abrir sites somente com HTTPS, com aviso quando o site não oferece.
- Bloquear cookies de terceiros e bloqueio estrito de rastreadores.
- Dificultar a identificação do computador (impressão digital).
- Não revelar o endereço de rede pelo WebRTC.
- Abas em Modo Privacidade não entram no histórico (ligado por padrão).

## 1.09 — 28/12/2026

- Modo Privacidade por aba: no botão direito da aba, “Modo Privacidade Nesta Aba”. Com ela à vista, a janela não aparece em prints nem gravações; fora de vista, a aba aparece só como “Aba privada”. A aba protegida leva um escudo colorido, também ao lado do endereço.

## 1.08 — 28/12/2026

- Corrigido: depois de abrir o Monitor de Atividade, trocar entre claro e escuro quebrava no meio. As letras ficavam com a cor do tema anterior, o check de “Aparência” não mudava e a escolha não era salva.

## 1.07 — 28/12/2026

- O efeito de vidro com brilho e borda ao passar o mouse nos botões saiu; ficou um realce liso e discreto.

## 1.06 — 28/12/2026

- Corrigido: a tela “Este PC” mostrava a versão como 1.4.0 em vez de 1.04.

## 1.05 — 28/12/2026

- O ícone do site aparece ao lado do endereço depois que a página carrega.

## 1.04 — 28/12/2026

- Energia: campo “Consumo do monitor, em watts”; preenchido, substitui a estimativa. Entrou no lugar do campo da potência da fonte.

## 1.03 — 28/12/2026

- Energia: novo tipo “LCD” (o atual, com o mesmo cálculo do LED), para ninguém marcar “LCD antigo” por engano.
- Energia: campo opcional com a potência da fonte do monitor, usada como limite da estimativa.

## 1.02 — 28/12/2026

- Corrigido: o monitor parava de atualizar tudo quando não havia nenhuma página aberta (o motor de páginas desliga e a consulta a ele falhava).
- Os gráficos voltaram a deslizar sem parar, em ritmo constante, como antes da 1.01.
- No alto do Painel, a memória entrou no lugar dos quadros por segundo (que continuam na tela Gráficos).
- A Apple saiu dos créditos: nada dela é usado no código.

## 1.01 — 28/12/2026

Primeira versão numerada neste formato.

**Visual**
- Vidro nos botões ao passar o mouse; fundo translúcido no monitor, nos Ajustes, nos Downloads e na nova aba.
- Fundo colorido animado, bem lento, que para com a janela em segundo plano.
- Gráficos com degradê e um só estilo, com tipo e cores à escolha em Ajustes › Desempenho.
- Monitor com modo claro. Títulos e rótulos em maiúsculas.

**Telas**
- Ajustes e Downloads abrem em abas. Área Sobre com versão, créditos e frase do navegador.
- Notícias (RSS) e tempo na página inicial, desligados até a pessoa escolher portais ou cidade.
- Botão Salvar na conta de energia.
- Medidores só de leitura deixaram de ser clicáveis e ganharam rótulo.
- Ventoinha em arco-íris: anel e pás trocam de cor juntos, devagar, separados do giro.

**Desempenho**
- Ventoinhas e transições a 30 quadros por segundo, deslizar dos gráficos a 24, fundo a 8.
- Transições de cerca de meio segundo; o que não mudou não é redesenhado.
- Placa de vídeo medida na máquina de desenvolvimento, antes e depois: Temperaturas 10,6% → 5,1%, Painel 6,0% → 3,8%, Gráficos 4,3% → 2,9%.

## 1.0.0

Navegador inicial: abas, favoritos, histórico, bloqueador de anúncios, senhas com Windows Hello, extensões, modo privacidade, Monitor de Atividade e instalador.
