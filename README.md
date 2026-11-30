# LolLeve

Alternativa leve ao Blitz (~30 MB de RAM em vez de ~1 GB). Usa só APIs oficiais da Riot.

<p align="center"><img src="docs/screenshot.png" alt="Janela do LolLeve com a build do Aatrox no topo" width="520"></p>

- **Aceita a partida** automaticamente.
- Quando você **trava o campeão**, importa:
  - **Runas** (página "LolLeve: Campeão"),
  - **Feitiços** (o Flash fica na tecla que você já usa),
  - **Build de itens** (aparece na loja dentro do jogo: iniciais, botas, build principal em ordem, situacionais e ordem das habilidades).
- As builds vêm de **partidas ranqueadas solo/duo de Challenger e Grão-Mestre** (BR, KR, EUW, NA), **só do patch atual**.
  Pra cada campeão e rota, ele escolhe a opção com **maior taxa de vitória com amostra confiável**
  (limite inferior de Wilson: 56% em 500 jogos ganha de 100% em 2 jogos).

## Como funciona

O app junta duas APIs oficiais da Riot:

- **LCU (League Client API):** a API local que o próprio cliente do LoL expõe enquanto está aberto. O LolLeve lê a porta e a senha do arquivo `lockfile` na pasta do jogo e, por ela, aceita a partida e grava runas, feitiços e o conjunto de itens.
- **Riot Games API:** de onde vêm as partidas de Challenger e Grão-Mestre. Um coletor roda em segundo plano, respeita o limite de requisições de cada região (20/s e 100 a cada 2 min) e guarda as estatísticas por campeão e rota.
- **Data Dragon:** nomes, ícones e o patch atual.

As estatísticas ficam salvas no PC. Quando o campeão é travado, ele escolhe para cada parte (runas, feitiços, itens iniciais, botas, build e habilidades) a opção com maior limite inferior de Wilson, que equilibra taxa de vitória e tamanho da amostra.

## Chave da API da Riot
1. Entre em https://developer.riotgames.com com sua conta Riot.
2. Copie a **Development API Key** (começa com `RGAPI-`) e cole no LolLeve → **Salvar**.
3. A chave de desenvolvimento **expira a cada 24 h**. Quando expirar, o app avisa ("chave expirada"): é só gerar outra e colar.
   As estatísticas já coletadas ficam salvas.
   Pra não expirar: no site, *Register Product → Personal API Key* (a Riot aprova em alguns dias).

## Onde ficam as coisas
- Programa: `%LOCALAPPDATA%\Programs\LolLeve\LolLeve.exe`
- Dados/config/log: `%APPDATA%\LolLeve\` (a chave é salva criptografada pelo Windows)
- `LolLeve.exe --tray` abre direto minimizado perto do relógio.

## Compilar
```
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o "%LOCALAPPDATA%\Programs\LolLeve"
```

## Testes

- `LolLeve.exe --selftest`: roda o pipeline com partidas sintéticas e grava o resultado em `%APPDATA%\LolLeve\selftest.txt`, sem mexer no cliente.
- `LolLeve.exe --screenshot`: gera um print da janela com uma build de exemplo.

## Estrutura

```
Program.cs, MainForm.cs   inicialização, janela e ícone na bandeja
Config.cs                 configurações (chave da API criptografada com DPAPI)
Lcu/                      conexão com o cliente do LoL e reação à seleção de campeões
Data/RiotApi.cs           cliente da API da Riot com controle de limite por região
Data/Collector.cs         coleta de partidas de alto elo em segundo plano
Data/MatchParser.cs       extrai runas, feitiços, itens e habilidades de cada partida
Data/StatsStore.cs        estatísticas por campeão e rota e escolha da melhor opção
Data/DataDragon.cs        dados estáticos do jogo (patch, nomes, ícones)
Ui/                       tema escuro, visualização da build e tela da chave
SelfTest.cs               autoteste e geração de print
```

## Tecnologias

C#, .NET 10, Windows Forms, HttpClient e System.Text.Json, sem bibliotecas externas.

---

LolLeve isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games, and all associated properties are trademarks or registered trademarks of Riot Games, Inc.
