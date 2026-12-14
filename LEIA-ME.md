# Controle Financeiro 2.0

Reescrita completa em **WPF (.NET 8)** com banco **SQLite** (System.Data.SQLite), temas claro/escuro e ambientes de Teste e Oficial separados.

## Como abrir e rodar

1. Instale o **Visual Studio 2022** (17.8 ou mais novo) com a carga de trabalho **"Desenvolvimento para desktop com .NET"**.
2. Abra `ControleFinanceiro.sln`.
3. Ao lado do botão ▶ Iniciar, escolha a configuração:
   - **Teste**: gera `ControleFinanceiro.Teste.exe` e usa a base `financeiro_teste.db`. Mostra a faixa laranja.
   - **Oficial**: gera `ControleFinanceiro.exe` e usa a base `financeiro.db`, com os seus dados reais.
4. Pressione F5. Na primeira compilação, o Visual Studio baixa o pacote `System.Data.SQLite.Core` pelo NuGet sozinho.

**Ícone:** copie o `financeiro.ico` da pasta da versão antiga para `Recursos\`. Sem ele, o programa compila normalmente, só que com o ícone padrão do Windows.

## Onde ficam os dados

| O quê | Onde |
|---|---|
| Base oficial | `%LocalAppData%\ControleFinanceiro\financeiro.db` |
| Base de teste | `%LocalAppData%\ControleFinanceiro\financeiro_teste.db` |
| Backups | `Documentos\ControleFinanceiro\Backups\Oficial` (ou `\Teste`). A pasta pode ser trocada em Configurações. |

Por padrão, o programa faz um backup automático sempre que é fechado e guarda os 10 mais recentes.

## Usar em mais de um computador (OneDrive ou Dropbox)

Mesmo modelo do Campanha FC. O programa trabalha sempre no banco do computador. Ao fechar, se houve alteração, faz o backup e manda uma cópia para `OneDrive (ou Dropbox)\Controle Financeiro\`. Ao abrir, se outro computador mandou dados mais novos, atualiza o banco local, guardando antes um backup dele.

- Na primeira vez que abrir, se achar o OneDrive ou o Dropbox, o programa pergunta se você quer sincronizar.
- Em Configurações › Sincronização entre computadores: ligar/desligar, pasta usada e lista de computadores (com "Remover computador").
- Os avisos (dados que ainda não chegaram, os dois lados alterados, programa aberto no outro computador) só aparecem com dois ou mais computadores.
- Use um computador de cada vez. No programa de Teste, a sincronização fica sempre desligada.
- As preferências deste computador (sincronização) ficam em `%LocalAppData%\ControleFinanceiro\preferencias_oficial.txt`, fora do banco.

## Gerar o instalador (versão Oficial)

1. Instale o **Inno Setup** 7 ou 6 (gratuito): https://jrsoftware.org/isdl.php. Só é preciso fazer isso uma vez.
2. Dê dois cliques em `Instalador\Gerar-Instalador.bat`.
3. O instalador fica em `Instalador\Saida\Instalador Controle Financeiro.exe`, e cada vez que você gera, o novo grava por cima do anterior.

- O instalador já leva o .NET junto, então funciona em qualquer Windows 10/11 de 64 bits sem instalar mais nada.
- Ele instala só para o usuário atual e não pede senha de administrador.
- **Para lançar uma nova versão**, aumente o `<Version>` no `ControleFinanceiro.csproj` (por exemplo, de 2.0.0 para 2.1.0) antes de gerar. Ao instalar por cima, o Windows reconhece como atualização.
- **Desinstalar não apaga os seus dados nem os backups.**

## Skin na área de trabalho (Rainmeter)

Em Configurações › Skin na área de trabalho. O programa escreve a skin em `Skins\ControleFinanceiro\Resumo.ini` (no Teste, `ControleFinanceiroTeste`) dentro da pasta de skins do Rainmeter e manda o Rainmeter recarregar sempre que algo muda no banco, quando você mexe nas opções e a cada 30 minutos (`Servicos/SkinServico.cs`). Com o programa fechado, a skin mostra os últimos valores. A engrenagem da skin abre o programa com `--skin`, que vai direto para Configurações; como o programa abre uma vez só, se ele já estiver aberto a janela existente é que vai para lá. As escolhas (tamanho, opacidade, fundo, cor, seções, esconder valores) ficam em `preferencias_*.txt`, por computador.

## Atualização automática (GitHub)

A versão Oficial instalada procura uma versão nova ao abrir, na última **Release** do repositório `cristiancrocha85/ControleFinanceiro`. Se a versão da Release (a tag, por exemplo `v2.3.0`) for maior que a instalada, o programa pergunta se quer atualizar. Ao aceitar, ele baixa o instalador anexado, faz o backup e a sincronização normais, fecha, instala em silêncio e abre de novo. Também dá para procurar à mão em Configurações › Atualização do programa. A versão de Teste não se atualiza sozinha.

**Para lançar uma versão nova:**

1. Aumente o `<Version>` no `ControleFinanceiro.csproj` (por exemplo, de 2.4.0 para 2.5.0).
2. Escreva a seção `## v2.5.0` no topo do `Novidades.md`.
3. Envie para a branch `main` do GitHub.

O GitHub Actions (`.github\workflows\publicar-versao.yml`) percebe que ainda não existe a Release `v2.5.0`, compila a versão Oficial, gera o instalador e publica a Release com ele anexado e as novidades. Acompanhe na aba **Actions** (uns 5 a 10 minutos). Se a Release da versão já existir, ele não faz nada.

Para só testar se o instalador está sendo gerado, sem publicar: aba Actions › Publicar versão › **Run workflow**; o instalador fica para baixar no fim da execução.

## Organização do código

```
ControleFinanceiro/
├─ ControleFinanceiro.sln / .csproj
├─ App.xaml(.cs)          início: cultura pt-BR, banco, tema, PIN
├─ Infra/                 Ambiente (Teste/Oficial), Db (SQLite), Dinheiro, Tema, MVVM, conversores
├─ Modelos/               classes de dados
├─ Repositorios/          todo o SQL fica aqui
├─ Servicos/              cálculos (juros, custo médio), cotações, backup, PIN
├─ ViewModels/            lógica de cada tela
├─ Views/                 telas (XAML)
├─ Temas/                 Escuro.xaml, Claro.xaml (cores), Estilos.xaml (controles), Icones.xaml
├─ Recursos/              ícone e logo
└─ Instalador/            ControleFinanceiro.iss, Gerar-Instalador.bat e a pasta Saida
```

- **Valores em dinheiro** usam `decimal` no C# e são gravados no banco em **centavos** (INTEGER). Isso evita os erros de arredondamento do `double`.
- **Para mudar uma cor do tema**, edite `Temas/Escuro.xaml` ou `Temas/Claro.xaml`. As chaves precisam ser iguais nos dois arquivos.
- **Para mudar a estrutura do banco no futuro**, adicione um bloco `if (versao < 6) { ... }` em `Db.Inicializar()` e aumente `VersaoSchema`. A versão fica salva em `PRAGMA user_version`.

## Telas extras

- **Cartões:** compras parceladas, faturas por mês de fechamento e pagamento da fatura.
- **Lançamentos → Importar extrato:** lê arquivos OFX ou CSV do banco, sugere categorias, aprende com as suas escolhas e ignora o que já foi lançado.
- **Metas:** objetivos de economia, ligados ou não a uma caixinha ou aplicação de Investimentos.
- **Relatório anual:** categoria × mês e comparação com o ano anterior. O botão "Abrir em PDF" gera o PDF, com o logo, e abre no visualizador do Windows, de onde você salva ou imprime. Usa a biblioteca QuestPDF, baixada sozinha pelo NuGet na primeira compilação.
- **Rendimento automático da renda fixa:** cada aplicação pode render por % do CDI, % da Selic, IPCA + taxa, prefixado ou poupança. O programa baixa as taxas oficiais do Banco Central e calcula o valor bruto (antes do IR) dia útil a dia útil, uma vez por dia ao abrir ou no botão "Atualizar rendimentos". Aplicações em "Manual" continuam sendo atualizadas à mão.
- **App do celular:** o app (repositório `controle-financeiro-celular`) grava um arquivo JSON por lançamento na pasta `Controle Financeiro\celular` do OneDrive (Oficial) ou `Controle Financeiro\celular_teste` do Dropbox (Teste). O programa importa esses arquivos ao abrir, ao fechar e, **enquanto está aberto, sozinho alguns segundos depois que eles chegam** (vigia a pasta e confere a cada minuto). Também grava o `resumo.json` com os saldos, as faturas, as contas a vencer e os lançamentos dos últimos 60 dias, que o celular mostra. Lançamentos com erro vão para `pendentes\erros`, com o motivo num `.txt`. A pasta e o botão "Sincronizar agora" ficam em Configurações › App do celular. Os lançamentos pelo Google Forms foram retirados na versão 2.3.0.
- **Avisos ao abrir:** contas vencidas ou vencendo, faturas, aplicações vencendo e metas no fim do prazo. Pode ser desligado em Configurações.

## Cotações e taxas (precisam de internet)

- **Câmbio** (dólar, euro...): AwesomeAPI, a mesma que a versão antiga usava.
- **Ações e FIIs**: brapi.dev. Sem chave, só PETR4, VALE3, MGLU3 e ITUB4 funcionam; a chave gratuita é informada em Configurações.
- **Moedas digitais**: CoinGecko, com preço em reais. Para adicionar outra moeda, use o identificador que aparece no final do endereço da moeda no site coingecko.com.
- **CDI, Selic e IPCA**: API pública do Banco Central (SGS), sem chave.

Sem internet, tudo continua funcionando. No câmbio, você digita a cotação à mão. Nas moedas digitais, o programa mostra a última cotação que ficou salva.

## Esqueci o PIN

1. Abra o arquivo `.db` no [DB Browser for SQLite](https://sqlitebrowser.org).
2. Na tabela `config`, deixe vazios os valores das chaves `pin_hash` e `pin_sal`.
3. Grave as alterações.
