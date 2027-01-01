![Viglipso — Seu sistema. Em tempo real.](Marca/GitHub/Viglipso-banner.png)

# Viglipso

Painel para Windows 11 x64 com sensores compactos, alertas de temperatura, menu de jogos e integrações opcionais. Passe o mouse sobre CPU, GPU, RAM ou disco para abrir os dados. Afaste o cursor para recolher o bloco.

Fork independente de [PainelDesktop 1.2.3](https://github.com/Candidon7/PainelDesktop) de CandidoN7. Use uma pasta separada da instalação original.

[Manual](MANUAL.md) · [Guia da marca](Marca/Guia.md) · [Estudo visual do painel](Marca/Normal.png)

**Novo na versão 1.4.0** — [Controle de ruído dos AirPods Pro](MANUAL.md#airpods-pro) com Cancelamento, Transparência e três intensidades do Adaptativo. Requer o serviço opcional [WPods](https://github.com/FPNDev/wpods), instalado à parte.

## Baixar e abrir

[Baixar Viglipso 1.4.0 para Windows x64](https://github.com/Dev-Kenji/Viglipso/releases/download/v1.4.0/Viglipso-1.4.0-win-x64.zip) · [Notas e SHA-256](https://github.com/Dev-Kenji/Viglipso/releases/tag/v1.4.0)

Extraia o ZIP completo em uma pasta de sua conta e abra **Viglipso.exe**. O pacote inclui o .NET. Não requer instalação nem privilégios de administrador. O executável não tem assinatura digital.

Pulso é o tema inicial em instalações novas. Para usá-lo com preferências existentes, clique duas vezes no ícone da bandeja e escolha **Temas → Barra inteira → Pulso → Salvar e fechar**. Use **Herdar** nos blocos com personalização individual para que acompanhem a barra.

![Barra compacta com o tema Pulso](Marca/Barra.png)

![Sensor da CPU expandido em estado de alerta](Marca/Alerta.png)

Imagens renderizadas pelo aplicativo com leituras simuladas. Os alertas são referências visuais. Consulte o manual para os limites e as fontes de dados.

## Compilar a partir do código (opcional)

Instale o [SDK .NET 10 x64](https://dotnet.microsoft.com/pt-br/download/dotnet/10.0). Abra o PowerShell na pasta do projeto.

```powershell
dotnet publish .\Viglipso.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o .\bin\Viglipso
.\bin\Viglipso\Viglipso.exe
```

Para executar em outro computador, copie a pasta publicada inteira para um local com permissão de escrita. Clique duas vezes no ícone da bandeja para personalizar os blocos.

## O que instalar para cada métrica

| Dado | Fonte e configuração |
| --- | --- |
| Uso de CPU e RAM, rede, espaço e atividade do disco, volume | Recursos do Windows. Não exigem monitor externo. |
| Uso da GPU | HWiNFO ou contadores do Windows quando disponíveis. |
| Temperaturas de CPU, GPU, hotspot, chipset e disco | Recomendamos [HWiNFO64](https://www.hwinfo.com/download/) em modo de sensores. Use memória compartilhada ou relatórios do Gadget conforme o [manual](MANUAL.md#hwinfo64-e-batteryhub). Alguns sensores dependem do hardware e do modo de leitura. |
| Mouse Logitech G502 X PLUS | [Logitech G HUB](https://www.logitechg.com/pt-br/software/ghub) em execução. O painel tenta a interface local e, como alternativa, o último valor salvo. |
| AirPods Pro compatíveis | [Conexão e reconhecimento](MANUAL.md#airpods-pro) pelo endereço Bluetooth local. A bateria é estimada via BLE. O controle de ruído usa o WPods. |
| Outros periféricos | [BatteryHub](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor) com integração que atualize %LOCALAPPDATA%\WirelessBattery\status.json. A instalação padrão pode não gerar esse arquivo. |
| Cotas | [Codex CLI](https://developers.openai.com/codex/cli/) ou sessões locais compatíveis. O detalhamento adicional usa o CLI do [T3 Code](https://github.com/pingdotgg/t3code) configurado. |
| Música | [Spotify para Windows](https://www.spotify.com/download/windows/) e sessão de mídia ativa. Alguns comandos dependem de spotify_cli.exe. |
| Clima | Open-Meteo, sem aplicativo adicional. Ative o bloco e escolha uma cidade. |

### Biblioteca de jogos

Atalhos manuais funcionam sem Node.js. Para procurar instalações da Steam e Epic, instale [Node.js](https://nodejs.org/) no caminho padrão e defina a variável de usuário VIGLIPSO_GAME_SCAN como 1. Reinicie o painel e habilite Jogos. Para Hydra, instale também classic-level na pasta GameScan ao lado do executável com `npm install classic-level@3`. O leitor cria uma cópia temporária da base local e um cache de jogos. Revise os atalhos encontrados.

### Privacidade

O painel grava preferências e caminhos ao lado do executável. Não envie a pasta de execução, sessões, diagnósticos sem revisão, arquivos de bateria ou capturas com dados pessoais. Codex e clima começam desativados. O bloco Codex pode consultar limites da conta pelo CLI e ler arquivos locais de sessões. A busca de cidades envia o texto digitado ao Open-Meteo e a previsão usa as coordenadas da cidade. A verificação de versões consulta o GitHub.

### Créditos

Código original sob [licença MIT](LICENSE), copyright 2026 CandidoN7. [Municípios brasileiros](https://github.com/kelvins/municipios-brasileiros) sob [licença MIT própria](Municipios-LICENSE.txt), copyright 2016 Kelvin S. do Prado. Dados de [Open-Meteo](https://open-meteo.com/) e [GeoNames](https://www.geonames.org/). Fonte Manrope sob [SIL OFL](Marca/Fonte/OFL.txt).
