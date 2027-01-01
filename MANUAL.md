# Viglipso para Windows

No Windows 11 x64, extraia o ZIP da [release](https://github.com/Dev-Kenji/Viglipso/releases/latest) em uma pasta com permissão de escrita. O .NET já está incluído. Execute Viglipso.exe. Se já houver uma instância aberta, use o ícone na bandeja do Windows. Para sair, clique com o botão direito e escolha Fechar painel.

## AirPods Pro

### Conectar ao Windows

1. Ative o Bluetooth em **Configurações → Bluetooth e dispositivos**. Abra o estojo com os dois fones dentro e coloque-o em modo de emparelhamento até a luz piscar em branco. Nos estojos com botão traseiro, mantenha-o pressionado. Para outros modelos, siga o [guia da Apple](https://support.apple.com/pt-br/guide/airpods/dev499c9718b/web).
2. Escolha **Adicionar dispositivo → Bluetooth**, selecione o par e confirme que o Windows reproduz áudio nos fones.
3. No Viglipso, dê dois cliques no ícone da bandeja. Em **Painéis**, habilite **Baterias** e salve.

### Escolher o par no Viglipso

Com os AirPods conectados, abra o **Windows PowerShell** como usuário comum. Execute o bloco inteiro. Ele lista os nomes dos dispositivos Bluetooth clássicos, pede o número do par e grava somente a variável de usuário `VIGLIPSO_AIRPODS_ADDRESS`. Se não reconhecer o nome, pressione Enter para cancelar.

```powershell
$pares = @(Get-PnpDevice -Class Bluetooth -PresentOnly |
    Where-Object { $_.InstanceId -match '^BTHENUM\\DEV_([A-F0-9]{12})\\' })
for ($i = 0; $i -lt $pares.Count; $i++) {
    Write-Host ($i + 1) $pares[$i].FriendlyName
}
if ($pares.Count -eq 0) {
    Write-Host 'Conecte os AirPods pelo Bluetooth e tente de novo.'
} else {
    $n = 0
    if ([int]::TryParse((Read-Host 'Número dos AirPods'), [ref]$n) -and $n -ge 1 -and $n -le $pares.Count) {
        $id = $pares[$n - 1].InstanceId
        if ($id -match '^BTHENUM\\DEV_([A-F0-9]{12})\\') {
            [Environment]::SetEnvironmentVariable('VIGLIPSO_AIRPODS_ADDRESS', $Matches[1], 'User')
            Write-Host 'Par salvo. Feche o Viglipso pela bandeja e abra pelo Explorador.'
        }
    }
}
```

**Feche o painel pela bandeja e abra o Viglipso.exe pelo Explorador.** Para trocar de par, repita a seleção. Para remover o vínculo, exclua a variável em **Editar as variáveis de ambiente da sua conta** e reabra o painel.

### Como funciona o reconhecimento

O Viglipso consulta o Windows pelo endereço Bluetooth clássico de 12 dígitos hexadecimais salvo na sua conta. O nome serve para escolher o par. O controle de ruído envia o endereço ao serviço local WPods. O endereço é um identificador pessoal acessível aos programas da conta. Não compartilhe a variável, capturas ou logs com esse dado.

A bateria funciona separadamente. Com o par conectado, o painel estima a carga por anúncios Bluetooth LE de AirPods Pro compatíveis próximos. Anúncios semelhantes podem interferir. Um traço indica leitura indisponível ou vencida. A carga do estojo pode aparecer ao abrir a tampa.

### Controle de ruído

- Instale separadamente o [WPods](https://github.com/FPNDev/wpods) se quiser controlar os modos. A integração foi testada com a versão 0.4.5. O instalador requer administrador, instala serviço e drivers USB/IP, pode interromper o Bluetooth e solicitar reinicialização. Confira a compatibilidade do adaptador e tenha uma alternativa para mouse e teclado Bluetooth. O Viglipso não instala esses componentes.
- Mantenha o serviço **WPodsService** em execução. Se o canal estiver ocupado, saia do aplicativo WPods pela bandeja e deixe o serviço ativo. A integração usa um canal local interno do WPods que pode mudar em versões futuras.
- Coloque os dois fones e clique nos ajustes ao lado do estojo. Escolha **Cancelamento**, **Transparência** ou **Adaptativo**. **Mais ambiente**, **Equilibrado** e **Mais isolamento** ativam o Adaptativo com a intensidade escolhida. O modelo e o firmware precisam oferecer suporte.
- Aguarde a confirmação. O destaque indica o estado lido nos fones. Clique na seta circular para consultar de novo, por exemplo, após mudar o modo pela haste. Esc fecha a janela.
- Se não houver resposta, confira a conexão de áudio, a seleção do par e o serviço. Reconecte os fones e atualize. A bateria pode funcionar mesmo quando o controle está indisponível.


## Personalizar
Dê dois cliques no ícone da bandeja. Ctrl+K pesquisa as seções, inclusive sem acentos. Enter abre o primeiro resultado e Esc limpa a busca. Em Geral, configure a inicialização com o Windows e os gráficos de CPU e GPU. Em Painéis, selecione uma linha para mudar sua ordem ou use o interruptor para ocultá-la.

Pulso é o tema padrão. O ciano indica o estado normal, o laranja sinaliza atenção e o vermelho indica alerta crítico. Em Temas, escolha o destino e passe o mouse sobre as cores para experimentar na amostra. Clique para escolher. Em Aparência, Sombra e Posição, use o controle ou digite valores com vírgula ou ponto. As setas ajustam um passo. Valores inválidos ficam em vermelho e voltam ao último valor aceito quando o campo perde o foco. Aplicar exibe a prévia. Salvar e fechar grava os ajustes. Cancelar descarta a prévia.

## Barra
- Passe o mouse sobre CPU, GPU, memória ou disco para abrir as leituras. CPU e GPU também mostram até 40 amostras quando os gráficos estão ativos. O ícone e o contorno ficam laranja/vermelho a partir de 80/90 °C na CPU ou PCH, 75/85 °C na GPU, 90/100 °C no hotspot e 60/70 °C no disco. São referências visuais. A memória não tem leitura térmica. Sensores dependem da configuração local do HWiNFO.
- Jogos abre a biblioteca. Digite para filtrar ou use Ctrl+F. Esc limpa e depois fecha. Use as setas e Enter. Clique com o botão direito para favoritar. Para ordenar, limpe a busca e arraste em Todos. Gerencie os caminhos em Atalhos. Os jogos, scripts e ícones pessoais não acompanham a distribuição.
- Em Som, clique na saída desejada. A troca também afeta comunicações do Windows. Gire a roda sobre qualquer parte do card Som, sem clicar, ou sobre o controle de volume. Cada passo para cima aumenta o volume em dois pontos percentuais e cada passo para baixo diminui em dois. As setas alteram um ponto. Esc fecha.
- Spotify depende do aplicativo e da sessão de mídia do Windows. Alguns comandos dependem de spotify_cli.exe. O painel de baterias aceita G HUB, AirPods Pro e WirelessBattery. Confira os requisitos no [README](README.md). O indicador Codex depende de sessões locais. Oculte integrações que você não usa.

Em Posição, escolha em qual monitor a barra aparece. Se ele for desconectado, a barra volta ao principal.

Alt+B traz a barra para a frente por 5 segundos; pressione de novo para esconder. Em jogos em tela cheia exclusiva ela pode não aparecer.

Enquanto a música toca, o bloco Spotify acende na cor da capa. Para desligar, use Geral → Luz da capa.

Gire a roda do mouse sobre o card do Spotify para mudar só o volume do Spotify.

Role a roda do mouse sobre a capa ou a barra de tempo para avançar ou voltar 5 segundos na mesma música.

## HWiNFO64 e BatteryHub

### Sensores do Viglipso

Mantenha os sensores do HWiNFO64 em execução, mesmo que minimizados. Quando a memória compartilhada está desligada ou sem dados válidos, esta versão lê o HWiNFO Gadget no Registro do usuário. O painel ignora dados sem atualização há mais de 30 segundos. O Gadget funciona com Shared Memory Support desativado.

Para configurar novamente, abra as configurações dos sensores, entre em HWiNFO Gadget e marque Habilitar relatórios para o Gadget. Selecione cada item abaixo e marque Valor do relatório no gadget. Clique em OK para gravar.

- No grupo de sensores da CPU, escolha CPU (Tctl/Tdie).
- Na GPU dedicada, escolha Temperatura GPU, Temperatura de ponto quente da GPU e Carga do núcleo da GPU.
- No grupo S.M.A.R.T. da unidade C, escolha Temperatura do disco.

Os índices podem mudar. A leitura usa o grupo e o nome do sensor em português ou inglês. Mantenha a unidade em Celsius.

Para as baterias, mantenha o [BatteryHub](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor) em execução. Antes de usar o painel, confira se o arquivo abaixo existe e é atualizado. A instalação padrão pode precisar de uma integração adicional. É necessária uma versão ou integração que atualize %LOCALAPPDATA%\WirelessBattery\status.json. O painel usa os campos updated e devices. Pelo BatteryHub, só aparecem dispositivos conectados com live ativo e porcentagem válida. Dados do BatteryHub com três minutos ou mais são descartados. A compatibilidade varia por dispositivo. Não é necessário mostrar os ícones do BatteryHub na barra do Windows.

## Clima (opcional)

Em Geral, escolha o estado para carregar a lista local e selecionar a capital; se quiser, troque o município. Fora do Brasil, use a busca mundial. Depois, habilite Clima em Painéis e salve. O bloco começa desligado. A busca envia o nome digitado ao Open-Meteo e, com o bloco ligado (inclusive em prévia), o painel envia as coordenadas da cidade a cada 15 minutos, ou 5 minutos após uma falha. Não usa GPS. A cidade escolhida fica salva em Preferencias.json.

Dados meteorológicos de [Open-Meteo](https://open-meteo.com/) e localidades de [GeoNames](https://www.geonames.org/). Lista de municípios de [kelvins/municipios-brasileiros](https://github.com/kelvins/municipios-brasileiros), licença MIT em Municipios-LICENSE.txt.

## Seus jogos e dados

A biblioteca começa vazia. Em Personalizar painéis → Atalhos, clique em Adicionar… para selecionar seus atalhos. Salve e feche. Use apenas arquivos de confiança.

Feche o painel pela bandeja antes de atualizar e guarde uma cópia da pasta. Preferencias.json, Biblioteca.json e Tema anterior.json podem conter caminhos e escolhas pessoais. Não publique sua pasta de uso. O indicador opcional do Codex lê dados de limite das sessões locais e começa desligado.


## Ajuda e suporte

Em Personalizar painéis → Suporte, acesse os formulários e verifique se há uma nova versão. Você pode revisar e copiar o diagnóstico antes de colar em um relato público. A cópia inclui versões, resolução, escala e categorias de falhas da sessão. O aplicativo não envia o diagnóstico automaticamente.

Em Aparência, ajuste Reflexo do cristal para controlar o brilho do acabamento Vidro cristal.
- **Visível no Win+D** (Geral, desligado por padrão): a barra continua na tela quando você mostra a área de trabalho.
