# Satisfactory Belt Balancer

Gerador de redes de **splitters e mergers** e **planta da fábrica** para o jogo [Satisfactory](https://www.satisfactorygame.com/).

Dado N entradas e M saídas (com taxas em itens/min), calcula automaticamente a rede de divisores e junções que entrega o fluxo desejado em cada saída — usando só peças que existem no jogo. E na aba Planta você desenha o chão de fábrica em escala real (1 quadrado = 1m), com as medidas oficiais das máquinas.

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

## Como funciona por dentro

O modo Clássico usa **Expand-and-Merge**:

1. Encontra o menor K = múltiplo de LCM(N, M) tal que K/N seja da forma 2ᵃ×3ᵇ
2. Constrói uma **árvore de split** recursiva (apenas divisores 1→2 e 1→3)
3. Constrói uma **árvore de merge** que agrupa os K fluxos em M saídas

Com **Fluxo out** definido, as taxas são reduzidas a pesos inteiros (ex: 100:25:25 → 4:1:1) e cada entrada é dividida em Σpesos partes, garantindo a proporção exata independente das entradas. Todo o fluxo é calculado com **frações racionais exatas** (`FlowFraction`) — sem erro de ponto flutuante.

> Alguns pares (N, M) são impossíveis no Clássico — por exemplo, 1→5 —  
> quando a divisão tem fator primo diferente de 2 e 3. O programa avisa e sugere o modo Manifold, que resolve qualquer caso.

## Download

➡️ **[Baixar a última versão](https://github.com/Vascon11/satisfactory-balancer/releases/latest)**

| Plataforma | Arquivo |
|---|---|
| Windows 10 / 11 | [SatisfactoryBalancer.exe](https://github.com/Vascon11/satisfactory-balancer/releases/download/v1.3.0/SatisfactoryBalancer.exe) |
| Linux (x64) | [SatisfactoryBalancer-linux](https://github.com/Vascon11/satisfactory-balancer/releases/download/v1.3.0/SatisfactoryBalancer-linux) |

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
    Services/                  ← BalancerGenerator (modos Clássico e Manifold)
    Entities/                  ← Splitter, Merger, ManifoldTap, terminais
    ValueObjects/              ← FlowFraction (aritmética racional exata)
    Aggregates/                ← BalancerNetwork

SatisfactoryBalancer.Avalonia/ ← App desktop (Avalonia UI)
  Controls/BalancerCanvas.cs   ← Diagrama do balanceador (pan, zoom, sobrecarga)
  Controls/PlantCanvas.cs      ← Planta da fábrica (grade 1m, undo, copiar/colar)
  Plant/MachineSpec.cs         ← Catálogo das máquinas (medidas e portas da wiki)
  Services/NetworkLayout.cs    ← Layout BFS + heurística baricêntrica
  MainWindow.axaml             ← Janela principal (abas Balanceador e Planta)

SatisfactoryBalancer.Tests/    ← Testes xunit do domínio
```
