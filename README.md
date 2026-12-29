# Monitor de Hardware para Windows (`0.0.1`)

Aplicativo local de janela única em português brasileiro para acompanhar uso, potência, memória, temperaturas e armazenamento no Windows 10/11, sem tabelas densas, sem janelas de terminal e sem coleta de rede.

## Download para Windows 10 e Windows 11 (64 bits, grátis)

- **[Baixar Monitor de Hardware `0.0.1` (`monitor-de-hardware-windows-0.0.1-win-x64.zip`)](https://github.com/samuelteixeiraoficial/monitor-de-hardware-windows/releases/download/v0.0.1/monitor-de-hardware-windows-0.0.1-win-x64.zip)**
- [Ver página de releases e arquivo de verificação (`SHA256SUMS.txt`)](https://github.com/samuelteixeiraoficial/monitor-de-hardware-windows/releases/latest)

Requer Windows 10 (versão 1803 ou superior) ou Windows 11 (`x64`).

### Como abrir no seu Windows

1. Clique no link acima para baixar o arquivo `monitor-de-hardware-windows-0.0.1-win-x64.zip`.
2. Clique com o botão direito no `.zip` baixado → **Extrair Tudo...** → **Extrair** (não execute o aplicativo de dentro do `.zip`).
3. Abra a pasta extraída e dê dois cliques em **`MonitorDeHardware.exe`**.
4. Na tela azul do Windows SmartScreen (*"O Windows protegeu o computador"*), clique em **Mais informações** → **Executar assim mesmo** e depois em **Sim** no pedido de permissão de administrador. Esse aviso aparece em aplicativos gratuitos `0.0.1` de código aberto sem certificado comercial pago (em computadores corporativos gerenciados ou com o *Controle Inteligente de Aplicativos* do Windows 11 ativo, o botão *Executar assim mesmo* pode não aparecer). **Nunca** desative o Microsoft Defender, o SmartScreen ou a Integridade de Memória (HVCI).

**Dica sobre temperaturas (`PawnIO` opcional):** se as temperaturas do processador ou da memória RAM não aparecerem na primeira abertura, clique em **Baixar PawnIO oficial** na faixa discreta no topo do próprio aplicativo, instale o driver oficial e reabra o programa. Se a faixa informar que o `PawnIO` está instalado mas não pôde ser aberto, reinicie o Windows ou verifique a Integridade de Memória (HVCI).

**Como remover:** feche o aplicativo e apague a pasta extraída. Se quiser apagar também os dados locais de interface criados pelo `WebView2`, remova `%LOCALAPPDATA%\MonitorDeHardware\WebView2`. Caso tenha instalado o `PawnIO` opcional separadamente, ele possui desinstalador próprio em *Aplicativos Instalados* do Windows.

---

## O que o aplicativo mostra

- **Processador:** percentual de uso, temperatura e gráfico recente (`1 min`, `5 min` e `15 min`).
- **Placa de vídeo:** uso, consumo em watts, temperatura, memória de vídeo (VRAM) e gráfico recente.
- **Memória RAM:** uso atual, total, espaço disponível e barra proporcional.
- **Temperaturas:** lista limpa com degradação honesta para `Indisponível` quando um sensor não é exposto pelo hardware ou pelo driver.
- **Armazenamento:** unidades locais montadas com espaço ocupado, espaço livre e temperatura quando o disco físico correspondente pode ser identificado com segurança.
- **Controles:** pausa/retomada (`Ao vivo` / `Pausado`), janela temporal e tema (`Claro`, `Escuro`, `Sistema`).

## Privacidade, leitura exclusiva e arquitetura

- **Somente leitura:** não altera rotação de ventoinhas, clocks, tensões, LEDs ou limites de energia.
- **Sem monitoramento de processos ou tráfego de rede:** não lista programas abertos nem contabiliza banda de internet.
- **100% offline e local:** os dados circulam exclusivamente em loopback `127.0.0.1` entre o coletor e a janela nativa `WebView2` integrada ao aplicativo. Nenhuma telemetria é enviada para a internet.
- **Encerramento limpo:** fechar a janela encerra imediatamente a coleta, fecha o servidor local e libera o driver/recursos com zero processo residual em segundo plano.

## Por que o Windows pede permissão de administrador (UAC)

O acesso a sensores de temperatura de núcleos do processador e módulos de memória RAM no Windows exige privilégios elevados (`requireAdministrator`). Sem essa permissão, grande parte das leituras físicas não é exposta pelo sistema.

## Driver opcional `PawnIO` (não embutido)

Este projeto **não** inclui o antigo driver `WinRing0` (bloqueado pelo Windows) e **não** redistribui o instalador `PawnIO_setup.exe`.

- Caso o `PawnIO` não esteja instalado (ou o Windows impeça sua abertura), o aplicativo continua funcionando normalmente e exibe uma faixa discreta no topo com link direto para a página oficial:
  `https://github.com/namazso/PawnIO.Setup/releases/latest`
- Instale apenas o instalador oficial assinado se desejar habilitar leituras adicionais de temperatura de CPU e módulos de memória RAM.

## Pré-requisitos técnicos

- Windows 10 (1803 ou superior) ou Windows 11 (`x64`).
- **Microsoft Edge WebView2 Runtime (Evergreen):** já vem instalado no Windows 11 e na maioria dos computadores com Windows 10. Caso falte em uma instalação antiga, o aplicativo avisa claramente e oferece o link oficial da Microsoft para instalação.

---

## Verificação técnica e compilação (desenvolvedores)

### Conferir integridade SHA-256 do `.zip` (PowerShell)

Compare o valor exibido abaixo com o arquivo `SHA256SUMS.txt` publicado na mesma release — **sem** desativar o Microsoft Defender, o SmartScreen ou a Integridade de Memória (HVCI):

```powershell
Get-FileHash .\monitor-de-hardware-windows-0.0.1-win-x64.zip -Algorithm SHA256
```

### Compilar e testar localmente (Windows com .NET 10 SDK)

```powershell
dotnet test tests/monitor_core_tests/monitor_core_tests.csproj -c Release
dotnet publish src/monitor_windows/monitor_windows.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:PublishTrimmed=false -o publish/win-x64
```

## Licenças e avisos de terceiros

Este repositório é distribuído sob a licença **MPL-2.0** (veja `LICENSE`). Avisos completos de componentes incorporados e dependências (`hardware_monitor` MIT, `LibreHardwareMonitorLib 0.9.6` MPL-2.0, `PawnIO.Modules` LGPL-2.1, `DiskInfoToolkit` MPL-2.0, `RAMSPDToolkit-NDD` MPL-2.0, `BlackSharp.Core` MPL-2.0, `HidSharp` Apache-2.0, `Microsoft.Web.WebView2` e `.NET 10` MIT) constam em `NOTICE`.
