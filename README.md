# TracaoGui – telas da Pico 2 (Dinamômetro Industrial)

A solução `TracaoGui.sln` tem duas telas sobre o mesmo núcleo (`TracaoGui.Core`):

| Projeto | O que é | Fala com o firmware por |
|---|---|---|
| **`src/TracaoGui.Wpf`** (novo, v0.6.0) | GUI do operador, entregável do TCC: amostra, sequência do ensaio, curva força × deformação, resultados e estatística | **protocolo JSON v1** (`Firmware_pico2/docs/protocolo-json-v1.md`) |
| `src/TracaoGui.App` | IHM de bancada antiga (Windows Forms), mantida intacta para depuração | CLI de texto de bancada (`TRACAO_BENCH_COMMANDS 1`) |

## GUI do operador (WPF)

### Como abrir e executar
1. Visual Studio 2022 (17.8 ou mais novo, carga de trabalho **Desenvolvimento para desktop com .NET**) → abrir `TracaoGui.sln`.
2. Botão direito em **TracaoGui.Wpf** → **Definir como Projeto de Inicialização**. **F5**.
3. Na barra superior escolha **Simulador** (sem máquina) ou a porta **COMx** da Pico e clique **Conectar**.

O executável se chama `DinamometroIndustrial.exe`. O simulador (`SimulatedPicoLink`) reproduz a máquina de estados, o
jog com homem-morto e uma curva de papel com ruptura (movimentos rápidos acelerados 8×; o ensaio roda a 20 mm/min
reais). O botão **Emergência (simulada)** só aparece com o simulador.

### Telas
- **Ensaio**: dados da amostra (operador, identificação, material, MD/CD, largura, gramatura, espessura), abertura de
  ensaio, sequência numerada com o próximo passo em destaque e explicação, força, deformação, tempo de ensaio, abertura
  atual entre garras, curva força × deformação ao vivo com marcador de Fmax, estado da máquina, fase, movimento, garras,
  referência, enlace, valor de cada entrada (sensor de referência, fins de curso, emergência), célula de carga e jog.
  **Tara** (2026-11-07): botão "Tara (zerar força)" no cartão da célula de carga (comando `tare`, firmware v0.6.0 ou
  posterior). Só com o carro parado e as garras abertas, em NÃO REF, PRONTO ou CONCLUÍDO; a Pico ainda recusa se a
  leitura estiver a mais de 4 % da capacidade do zero da calibração. A tara fica na RAM da Pico (some ao religar).
- **Calibração** (senha): calibração da célula de carga pela USB, sem o terminal serial – capacidade e taxa, massa,
  zero, massa pendurada, gravar na Pico (com data e hora do PC), tara, apagar; contador de calibrações e as 3 últimas
  datas (gravados na Pico) e o log das respostas da Pico. Cada calibração nova também vai para a tabela `calibracao`.
- **Resultados**: últimos ensaios (os de hoje voltam ao reabrir), marcação "Perto da garra", curvas sobrepostas,
  estatística da série (média ± desvio, CV da Fmax com meta ≤ 3,8 %, σ, índice, ε, TEA), exportar CSV, nova série.

Atalhos: **Esc** aborta; **F5** atualiza as portas. Jog: segurar o botão (mouse ou toque); soltar, sair do botão, trocar
de janela ou desconectar para o carro, e a Pico para sozinha 500 ms depois se o reenvio parar.

### Onde ficam os dados (v0.7.0)
- `%LocalAppData%\TracaoGui\tracao.db` – **banco SQLite** (`SqliteResultsStore`, Microsoft.Data.Sqlite). Fora do
  OneDrive de propósito: sincronizar um banco aberto pode corrompê-lo. Tabelas `ensaio` (amostra, resultado, "perto da
  garra", firmware, GUI, capacidade da célula, taxa, tara) e `curva` (deslocamento, força filtrada, leitura bruta,
  carimbo de tempo da Pico, um ponto por amostra a 80 Hz); visão `v_ensaio` com resistência, índice, deformação e
  validade (ISO 1924-2) para relatórios. Esquema versionado por `PRAGMA user_version` (1).
- `Documentos\TracaoGui\backup\tracao_AAAAMMDD.db` – cópia fechada do banco, uma por dia ao abrir a GUI (`VACUUM INTO`);
  esta pode ficar no OneDrive.
- `Documentos\TracaoGui\ensaios.csv` e `curvas\` – formato antigo. Importado **uma vez** para o banco na primeira
  execução da v0.7.0 (os arquivos não são apagados). "Exportar CSV" continua gerando o mesmo formato.
- `%LocalAppData%\TracaoGui\preferencias.json` – operador, últimos dados de amostra, abertura, velocidade e porta.
- A abertura de ensaio fica gravada **na Pico** (firmware v0.6.1); ao conectar, a caixa mostra o valor da Pico.

Se o banco não abrir, a GUI avisa na guia Resultados e continua gravando em CSV, como antes.

### Estrutura
| Pasta | Conteúdo |
|---|---|
| `TracaoGui.Core/Protocol` | `PicoJson` (mensagens e comandos), `ProtocolSession` (hb 250 ms, jog renovado a cada 200 ms, amostras perdidas), `SimulatedPicoLink` |
| `TracaoGui.Core/Results` | `TestRecord` (σ, índice, ε, TEA – ISO 1924-2), `SeriesStats`, `IResultsStore`, `SqliteResultsStore` (banco), `ResultsCsvStore` (exportação e importação) |
| `TracaoGui.Wpf/Themes/Theme.xaml` | Cores, fontes e estilos (os mesmos dos slides: fundo claro, grafite, azul #163769) |
| `TracaoGui.Wpf/ViewModels` | `MainViewModel` (tela Ensaio), `ResultsViewModel`, MVVM sem pacote externo |
| `TracaoGui.Wpf/Views` | `EnsaioView`, `ResultadosView` (XAML) |
| `TracaoGui.Wpf/Controls/CurveChart.cs` | Gráfico leve desenhado em `OnRender` (sem biblioteca) |

Fontes: usa **Inter** e **Inter Tight** se estiverem instaladas no Windows; senão cai para Segoe UI Variable / Segoe UI.

### Segurança
- A tela **não é proteção**: a parada de emergência física continua valendo. Os botões só ficam habilitados quando o
  firmware aceitaria o comando; o firmware recusa o resto e a tela mostra o motivo.
- Perder a USB **não para o ensaio** (autoridade local da Pico); a curva desse ensaio fica incompleta na tela.

## IHM de bancada (Windows Forms)

### Como abrir
1. Visual Studio 2022 → **Abrir um projeto ou solução** → `TracaoGui.sln`.
2. Em *Gerenciador de Soluções*, clique com o botão direito em **TracaoGui.App** → **Definir como Projeto de Inicialização**.
3. Duplo clique em `src\TracaoGui.App\MainForm.cs` abre o **editor visual** (arraste controles da Caixa de Ferramentas).
4. **F5** executa. Escolha a porta (COM10), **Conectar**.

> Feche o monitor serial do VS Code (ou qualquer outro programa) antes: só um programa abre a COM por vez.

### Estrutura
| Pasta | Conteúdo |
|---|---|
| `src/TracaoGui.Core` | Sem tela: canal serial (`IPicoLink`), interpretação das linhas (`PicoLineParser`), comandos (`PicoCommands`), estado (`PicoSession`, `MachineSnapshot`). |
| `src/TracaoGui.App` | Tela (`MainForm`) – só apresentação. |
| `tests/TracaoGui.Core.Tests` | Testes xUnit (Gerenciador de Testes: *Executar tudo*). |

### Segurança
- A tela **não é proteção**: a parada de emergência física continua valendo.
- O jog em modo bancada se auto-renova no firmware: a tela envia `jog 0` ao soltar o botão, perder o foco/captura,
  fechar, desconectar ou ficar sem telemetria. Se o cabo sair, o carro **não** para sozinho.
- Movimento só é habilitado marcando "Habilitar movimento". Teste primeiro com o motor desacoplado.

## Trocar o canal depois
`PicoSession` (bancada) e `ProtocolSession` (JSON) dependem só de `IPicoLink`. Para Modbus no futuro, implemente outro `IPicoLink`/camada equivalente sem
mexer na tela.
