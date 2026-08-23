# Satisfactory Belt Balancer

Gerador de redes de **splitters e mergers** e **planta da fábrica** para o jogo [Satisfactory](https://www.satisfactorygame.com/).

Dado N entradas e M saídas (com taxas em itens/min), calcula automaticamente a rede de divisores e junções que entrega o fluxo desejado em cada saída — usando só peças que existem no jogo. Na aba Planta você desenha o chão de fábrica em escala real (1 quadrado = 1m), com as medidas oficiais das máquinas. E na aba Produção você resolve a cadeia de fabricação inteira de qualquer item: quantas máquinas de cada receita e quanto de matéria-prima crua isso consome.

![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white)
![Linux](https://img.shields.io/badge/Linux-Fedora%20%7C%20Ubuntu%20%7C%20Arch%20%7C%20SteamOS-FCC624?logo=linux&logoColor=black)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)
![License MIT](https://img.shields.io/badge/license-MIT-green)

![screenshot](assets/screenshot.png)

## Como usar

### Aba Balanceador

Configure e clique em **Gerar**:

| Campo | O que é |
|---|---|
| **Entradas / Saídas** | Quantas esteiras chegam (N) e quantas saem (M) |
| **Fluxo in** | Itens/min de cada entrada, separados por vírgula (ex: `660, 660, 660`). Vazio = todas iguais |
| **Fluxo out** | Itens/min desejados em cada saída (ex: `376, 386, 396, 406, 416`). A soma deve bater com as entradas — nada se cria nem se perde. Vazio = divide igual |
| **Divisor** | O modo de geração (abaixo) |
| **Esteira** | O tier de esteira que você vai usar na construção (Mk.1–Mk.6) |

**Modos de geração:**

- **Clássico (1→2, 1→3)** — balanceamento exato com árvores de divisores e junções, como os balancers clássicos da comunidade. Cada saída recebe a proporção pedida *de cada entrada*. Limitação matemática: a divisão precisa fatorar em 2s e 3s (dá pra dividir por 2, 3, 4, 6, 8, 9, 12...; não dá por 5 ou 7 — o programa avisa e sugere o Manifold).
- **Manifold — consumo** — o jeito que 99% das fábricas reais são construídas: as entradas seguem como **pistas paralelas** e cada saída tem um **tap** (divisor comum 1→2) que alimenta o seu grupo de máquinas; o resto segue pela pista. Quando uma pista esgota, a saída completa o que falta da pista seguinte com uma junção. Aceita **qualquer** itens/min (até 376.5), porque quem sustenta a taxa é o consumo das máquinas (backpressure) — depois que os buffers enchem, cada saída recebe exatamente o que consome. Nenhum trecho carrega mais que a esteira de entrada original.

**Capacidade de esteira:** cada tier aguenta um máximo de itens/min (medidas da wiki): Mk.1 = 60, Mk.2 = 120, Mk.3 = 270, Mk.4 = 480, Mk.5 = 780, Mk.6 = 1200. Escolha o seu tier e o diagrama pinta de **vermelho** qualquer trecho acima da capacidade; a barra de status mostra o pico por trecho.

**Lendo o diagrama:** verde = entrada, azul = splitter, laranja = merger, verde-água = tap do manifold (as setas dizem `consome X` e `segue Y`), vermelho = saída. Arraste para mover, roda do mouse para zoom.

### Aba Planta

Chão de fábrica em escala real: **1 quadrado = 1m** (linha forte a cada 10m), com 17 máquinas do jogo nas medidas oficiais da wiki, agrupadas na barra lateral (Extração, Fornos, Produção, Fluidos, Avançado, Energia, Logística). Portas de entrada (verde) e saída (vermelho) de 2m nas posições certas.

**Controles:**

| Ação | Como |
|---|---|
| Colocar máquina | Clique na peça da barra lateral → o fantasma segue o mouse → clique posiciona (vermelho = colisão). Esc/botão direito cancela |
| Mover | Arraste a máquina (grupo selecionado move junto, com snap na grade) |
| Girar 90° | `R` ou clique direito rápido na máquina |
| Selecionar várias | Arraste com o esquerdo no vazio (retângulo) • `Ctrl`+clique adiciona/tira • `Ctrl+A` tudo |
| Copiar / colar / recortar | `Ctrl+C` / `Ctrl+V` (cola onde o mouse está) / `Ctrl+X` |
| Desfazer / refazer | `Ctrl+Z` / `Ctrl+Y` |
| Apagar | `Del` |
| Esteira | Botão 🛤 Esteira → clique nos pontos (roteamento em L ortogonal) → clicar numa porta (anel âmbar) conecta e finaliza; botão direito/Enter também finaliza |
| Menu rápido | Clique direito rápido no vazio → Divisor aqui / Junção aqui / Esteira a partir daqui |
| Navegar | Botão direito ou do meio arrasta o mapa • roda = zoom |

**Salvamento:** a planta tem **autosave automático** a cada mudança (volta sozinha quando você reabre o app) e botões **💾 Exportar** / **📂 Importar** para guardar ou compartilhar o desenho em `.json` (importar substitui o desenho atual — `Ctrl+Z` desfaz).

### Aba Produção

Calculadora de cadeia de produção, tipo satisfactory-calculator.com/satisfactorytools.com: adicione um ou mais itens-alvo com a taxa desejada (itens/min) e clique em **Calcular**.

| Campo | O que é |
|---|---|
| **+ Adicionar alvo** | Acrescenta outra linha de item+taxa — dá pra planejar vários produtos finais na mesma fábrica de uma vez; itens compartilhados entre alvos (ex: Lingote de Ferro usado por dois produtos diferentes) convergem num único passo |
| **Item / Taxa (itens/min)** | O item e quanto dele por minuto, em cada linha (botão `×` remove a linha) |
| **🔍** | Abre o buscador de receita (nome, ingrediente ou produto, entre as 272 receitas) — escolher uma preenche o item da linha e já trava aquela receita exata (inclusive alternativas) antes mesmo de calcular |

O resultado aparece em 3 áreas:

- **Centro — diagrama**: a árvore de produção desenhada (mesmo componente de pan/zoom da aba Balanceador) — verde = matéria-prima, azul = receita normal, laranja = receita alternativa, setas rotuladas com a taxa.
- **Esquerda — passos**: um card editável por receita, com **Overclock %** e, quando o prédio tem slot, **Somersloop** — mudar os valores recalcula a estimativa de máquinas/potência só daquele passo (ver limitação abaixo).
- **Direita — receitas alternativas, subprodutos e matéria-prima**: combo pra trocar a receita de qualquer item com mais de uma opção (clique **Recalcular** depois de ajustar); subprodutos (ex: Resíduo de Óleo Pesado ao lado do Plástico) numa seção própria; matéria-prima crua embaixo.

A barra de status mostra o total de passos, matérias-primas, subprodutos e a **potência total estimada** (MW, com `≈`).

O buscador de receita e as listas de resultado usam **ícones gerados** (forma + cor por
categoria/tier + inicial do nome) — não são a arte do jogo, que é material licenciado da
Coffee Stain Studios e não é redistribuída aqui.

**🏭 Gerar planta**: pega o último cálculo e coloca as máquinas (produção + extratores
de matéria-prima — Mineradora no tier escolhido em **Extrator**, Bomba d'Água, Extrator
de Petróleo) na aba Planta, agrupadas por tipo num grid simples, na mesma ordem
esquerda→direita do diagrama (matéria-prima → produto final). **Substitui** o desenho
atual da Planta — `Ctrl+Z` desfaz, igual **📂 Importar**. Não roteia esteira
automaticamente, só posiciona os blocos de máquina; ligar as esteiras fica por sua
conta. Item cru sem categoria de extrator no dataset (colecionável, ex: Madeira) não
vira máquina — aparece como aviso na barra de status da Planta.

> Limitações conhecidas:
> - Cadeias com ciclo de receita real (loops de subproduto) não são resolvidas — o programa avisa e pede pra trocar uma receita alternativa.
> - **Subprodutos não são deduzidos da demanda** de mais nenhum passo — aparecem só como sobra informativa (fazer isso direito exigiria resolver um sistema linear, já que as cadeias de subproduto do jogo costumam ser cíclicas).
> - O dataset só tem 3 categorias de extrator (mineral/óleo/água) — Gás Nitrogênio vem categorizado como "água", então a planta gerada usa Bomba d'Água por aproximação (no jogo ele sai de Poço de Recursos, prédio que esse dataset não modela à parte).
> - **Overclock/Somersloop usam uma fórmula aproximada de potência** (`potência ≈ potência-base × overclock% × (1 + slots)`), não a curva exata (super-linear) do jogo — serve pra ideia geral, não pra fechar o limite exato do gerador. Somersloop também não repropaga a economia de matéria-prima pra trás na árvore, só ajusta o passo local.
> - Prédios de potência variável (Converter, Quantum Encoder, Nuclear Power Plant) entram no total como estimativa (ponto médio da faixa).

#### Modo Manual

Alternativa ao modo Automático (botões **Automático**/**Manual** no topo da aba): em vez
de digitar um alvo e deixar o solver montar a árvore inteira, você monta peça por peça
num canvas livre — cada nó é **1 máquina física**.

| Ação | Como |
|---|---|
| Adicionar receita/extrator | Clique com o botão direito no vazio (clique curto, sem arrastar) → escolhe no menu |
| Ligar duas máquinas | Arraste a partir de uma porta (bolinha na borda do nó) até uma porta compatível de outro nó |
| Mover um nó | Arraste o corpo dele |
| Apagar | Clique num nó ou numa ligação pra selecionar, `Del` remove |
| Navegar | Arraste o vazio ou o botão direito (arrasto longo) faz pan • roda = zoom |

Sem nada ligado numa entrada, ela fica zerada — a máquina só "liga" quando você conecta
uma fonte. Cada entrada mostra **% de aproveitamento** (taxa recebida ÷ taxa ideal da
receita) — pode passar de 100% se a oferta for maior do que a máquina consome sozinha
(sobra, sinal de que talvez valha a pena adicionar outra máquina). A saída real trava no
gargalo: nunca produz mais do que 1 máquina consegue, mesmo com entrada sobrando.

> Limitações da v1: sem desfazer/refazer, sem copiar/colar, sem salvar/carregar o
> desenho (tudo se perde ao trocar de aba ou fechar o app) e só 1 ligação por porta de
> entrada (pra dividir uma fonte entre duas máquinas, usa dois nós extratores). Ciclos
> de ligação (A alimenta B que alimenta A) não travam o app — o nó em ciclo fica com
> contorno vermelho e taxa zerada.
> - Não calcula quantos extratores (minerador/bomba) são necessários, só a taxa de matéria-prima.

## Como funciona por dentro

O modo Clássico usa **Expand-and-Merge**:

1. Encontra o menor K = múltiplo de LCM(N, M) tal que K/N seja da forma 2ᵃ×3ᵇ
2. Constrói uma **árvore de split** recursiva (apenas divisores 1→2 e 1→3)
3. Constrói uma **árvore de merge** que agrupa os K fluxos em M saídas

Com **Fluxo out** definido, as taxas são reduzidas a pesos inteiros (ex: 100:25:25 → 4:1:1) e cada entrada é dividida em Σpesos partes, garantindo a proporção exata independente das entradas. Todo o fluxo é calculado com **frações racionais exatas** (`FlowFraction`) — sem erro de ponto flutuante.

> Alguns pares (N, M) são impossíveis no Clássico — por exemplo, 1→5 —  
> quando a divisão tem fator primo diferente de 2 e 3. O programa avisa e sugere o modo Manifold, que resolve qualquer caso.

A aba Produção usa um dataset embutido de itens/receitas/prédios (do projeto aberto [KirkMcDonald/satisfactory-calculator](https://github.com/KirkMcDonald/satisfactory-calculator), licença Apache 2.0) e resolve a cadeia (um ou vários alvos ao mesmo tempo) em duas fases, porque o mesmo item pode ser ingrediente em profundidades diferentes da árvore, ou vir de mais de um alvo (ex: Iron Rod é usado direto por Modular Frame *e* via Screw, mais fundo — a demanda só fecha depois que todo mundo que consome aquele item já contribuiu):

1. **Descoberta da estrutura** — DFS a partir de cada item alvo escolhendo uma receita por item (a primeira não-alternativa, ou a que você escolheu no painel de alternativas), detectando ciclo de receita no caminho.
2. **Acumulação por ordem topológica** (algoritmo de Kahn) — processa cada item só depois que **todos** os seus consumidores (de qualquer alvo) já contribuíram a demanda, daí emite um único passo por item com a taxa total já somada. Byproducts de cada receita entram numa lista à parte, sem realimentar essa acumulação.

O diagrama da aba Produção reaproveita o mesmo componente de desenho (pan/zoom) da aba Balanceador — `ProductionLayoutService` monta o grafo (passos + matéria-prima) com a mesma heurística de níveis por BFS + baricentro que `NetworkLayoutService` já usava, só adaptada pros tipos do domínio de produção.

## Download

➡️ **[Baixar a última versão](https://github.com/Vascon11/satisfactory-balancer/releases/latest)**

| Plataforma | Arquivo |
|---|---|
| Windows 10 / 11 | [SatisfactoryBalancer.exe](https://github.com/Vascon11/satisfactory-balancer/releases/download/v1.5.0/SatisfactoryBalancer.exe) |
| Linux (x64) | [SatisfactoryBalancer-linux](https://github.com/Vascon11/satisfactory-balancer/releases/download/v1.5.0/SatisfactoryBalancer-linux) |

## Instalação

### Windows 10 / 11

1. Baixe o `SatisfactoryBalancer.exe` em [Releases](https://github.com/Vascon11/satisfactory-balancer/releases/latest)
2. Dê dois cliques e execute — sem instalação, sem terminal

> Se o Windows Defender bloquear: clique em **"Mais informações" → "Executar assim mesmo"**

---

### Linux (x64)

**Download direto (sem instalar):**

```bash
# Baixe SatisfactoryBalancer-linux em Releases, depois:
chmod +x SatisfactoryBalancer-linux
./SatisfactoryBalancer-linux
```

**Instalar com atalho no menu GNOME** (requer .NET SDK 8 e git):

```bash
# Fedora
sudo dnf install dotnet-sdk-8.0

# Ubuntu / Debian
sudo apt install dotnet-sdk-8.0

# Arch / SteamOS
sudo pacman -S dotnet-sdk
```

```bash
git clone https://github.com/Vascon11/satisfactory-balancer.git
cd satisfactory-balancer
./install.sh
```

---

### Compilar e executar da fonte

```bash
dotnet run --project SatisfactoryBalancer.Avalonia/SatisfactoryBalancer.Avalonia.csproj
```

## Tecnologias

- **C# 12 / .NET 8** — 100% C#, sem HTML ou JavaScript
- **Avalonia UI 12** — UI desktop nativa (Linux, Windows, macOS)
- **DDD** — domínio isolado em `SatisfactoryBalancer/Domain/`

## Estrutura

```
SatisfactoryBalancer/          ← Domain library (algoritmos, value objects)
  Domain/
    Algorithms/                ← LcmExpander, SplitTreeBuilder, MergeTreeBuilder
    Services/                  ← BalancerGenerator (modos Clássico e Manifold),
                                  GameDatasetLoader, ProductionChainSolver
    Entities/                  ← Splitter, Merger, ManifoldTap, terminais,
                                  Item, Recipe, Building
    ValueObjects/              ← FlowFraction (aritmética racional exata),
                                  ItemId, RecipeId, BuildingId
    Aggregates/                ← BalancerNetwork, GameDataset, ProductionPlan
    Data/                      ← satisfactory-data.json (dataset embutido)

SatisfactoryBalancer.Avalonia/ ← App desktop (Avalonia UI)
  Controls/BalancerCanvas.cs   ← Diagrama genérico (pan, zoom, sobrecarga) — usado
                                  pelo Balanceador e pelo diagrama da aba Produção
  Controls/PlantCanvas.cs      ← Planta da fábrica (grade 1m, undo, copiar/colar)
  Plant/MachineSpec.cs         ← Catálogo das máquinas (medidas e portas da wiki)
  Services/NetworkLayout.cs    ← Layout BFS + heurística baricêntrica (balanceador)
  Services/ProductionLayoutService.cs ← Mesmo layout, adaptado pro grafo de produção
  Services/PlantGenerator.cs   ← ProductionPlan → máquinas posicionadas na Planta
  Services/ItemIcon.cs         ← Ícone geométrico gerado por item (não é arte do jogo)
  Controls/ManualProductionCanvas.cs ← Canvas do modo Manual (nós arrastáveis, portas)
  Manual/ManualProductionGraph.cs ← Modelo do modo Manual (nós, ligações, cálculo de %)
  RecipePickerWindow.axaml     ← Diálogo modal: buscador de receita (nome/ingrediente/produto)
  ExtractorPickerWindow.axaml  ← Diálogo modal: escolher extrator (item + tier + pureza)
  Localization/PtBrNames.cs    ← Tradução PT-BR de itens/receitas/prédios (só UI)
  MainWindow.axaml             ← Janela principal (abas Balanceador, Planta e Produção)

SatisfactoryBalancer.Tests/    ← Testes xunit do domínio
```
