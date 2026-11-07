# Changelog – GUI (TracaoGui)

Uma seção por versão (tag do git). Versão no `<Version>` dos projetos `TracaoGui.Core` e `TracaoGui.Wpf`.

## v0.7.0 (não publicada, 2026-11-07)
- **Banco SQLite** dos ensaios (cronograma S3, tarefa 3.2): `Results/SqliteResultsStore.cs` (ADO.NET genérico) e
  `Results/SqliteConnections.cs` (Microsoft.Data.Sqlite 8.0.10). Arquivo em `%LocalAppData%\TracaoGui\tracao.db`, fora do
  OneDrive. Tabelas `ensaio`, `curva` e `meta`; visão `v_ensaio` (resistência, índice, deformação, validade). Esquema 1
  em `PRAGMA user_version`; um banco de esquema mais novo é recusado.
- Rastreabilidade por ensaio: firmware, versão da GUI, capacidade da célula, taxa (do `hello`) e tara ativa (do `st`).
  A curva guarda também a leitura bruta do HX711 e o carimbo de tempo da Pico (`CurvePoint` ganhou `Raw` e `TimeUs`).
- Importa uma vez os ensaios do CSV antigo; cópia diária fechada (`VACUUM INTO`) em `Documentos\TracaoGui\backup`.
  Se o banco não abrir, a GUI volta ao CSV e avisa. `IResultsStore` separa a tela do armazenamento.
- Firmware v0.6.1: abertura no sensor 250 mm, abertura de ensaio de 40 a 210 mm (a faixa vem do `hello`), abertura
  gravada na Pico. Ao conectar, a caixa de abertura mostra o valor da Pico. Simulador e GUI de bancada atualizados.
- **Guia Calibração** (pedido do usuário, firmware v0.6.2): protegida por senha (bloqueio de operação; volta a pedir a
  senha ao sair da guia ou desconectar). Passos guiados (capacidade e taxa, massa, zero, massa pendurada, gravar), leitura
  ao vivo, captura com progresso, aviso de calibração não gravada, tara, `show`, apagar com confirmação e o log só com
  os comandos e as respostas da Pico (a telemetria de texto fica de fora). **Contador de calibrações e data/hora das 3
  últimas**, lidos da flash da Pico (mensagem `cal`); o `cal save` leva a data e a hora do PC.
- Guia Calibração com **jog** (segurar para mover, velocidades lentas de 1 a 50 mm/min e **limite de força**: afastando,
  o jog para sozinho na força escolhida, padrão 25 kgf; acima dela só aproxima) e passos na ordem do método do usuário:
  zero sem carga → aplicar a carga com o jog → valor de referência lido no indicador (kgf) → capturar a carga → gravar.
- Correções: barra de progresso com ligação de um sentido (`CaptureProgress` é só leitura); rolagem do log adiada para
  depois da atualização da lista ("ItemsControl is inconsistent with its items source").
- Banco: esquema 2 (migração automática do 1): tabela `calibracao` (cada calibração nova vista pela GUI: número,
  data da Pico, operador, massa, zero, span, contagens/kgf, capacidade, taxa, firmware) e `ensaio.calibracao_n` (qual
  calibração valia em cada ensaio).
- Simulador: calibração completa (captura de 2 s, contador e datas que sobrevivem a reconectar).
- Testes do Core: 79 (4 novos: mensagem `cal` e comando, calibração completa no simulador, histórico no banco sem
  duplicar, migração do esquema 1 para o 2 mantendo os dados).
- Testes do Core (antes da guia Calibração): 75 (5 novos do banco: ida e volta com curva e metadados, marcação, visão, importação do CSV, cópia
  diária, esquema mais novo). Rodados na nuvem com Mono.Data.Sqlite no lugar do Microsoft.Data.Sqlite; **compilar e rodar
  no Visual Studio** (a WPF não compila na nuvem).

## v0.6.0 (2026-11-07)
- GUI WPF do operador (protocolo JSON v1), botão de tara. Validada na bancada com o firmware v0.6.0.
