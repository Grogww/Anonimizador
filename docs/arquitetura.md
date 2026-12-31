# Anonimizador — Arquitetura

Decisões de estrutura da solução e da biblioteca. O *quê* e o *porquê* do produto estão em
[escopo.md](escopo.md); aqui fica o *como* está organizado.

## Pacotes

**Um único pacote NuGet na v1: `Anonimizador`.**

- `System.Text.Json` faz parte da plataforma no .NET 8, então o suporte a JSON fica no núcleo sem
  acrescentar dependência.
- Um pacote novo só se justifica quando traz uma **dependência que o núcleo não pode ter**. Candidatos
  previstos no backlog:

| Pacote futuro | Motivo da separação |
|---|---|
| `Anonimizador.Mcp` | Depende do SDK do MCP |
| `Anonimizador.Ner` (v2) | Depende de runtime ONNX |
| `Anonimizador.EntityFrameworkCore` | Depende do EF Core |

- Pacote separado de abstrações (`.Abstractions`) não está previsto: só faria sentido se terceiros
  precisassem estender a lib sem depender do núcleo.

## Plataforma

- A lib tem um único alvo, `net8.0`, e roda em .NET 8, 10 e 11.
- Multi-target (`net8.0;net10.0`) fica fora da v1. Os testes poderão rodar em mais de um runtime, o que
  dá cobertura sem complicar a lib.

## Projetos da solução

```
Anonimizador/
├─ src/
│  └─ Anonimizador/                    ← a lib (único projeto publicado)
├─ tests/
│  ├─ Anonimizador.Tests/              ← unitários, vetores NIST, propriedades
│  └─ Anonimizador.IntegrationTests/   ← SQL Server, PostgreSQL e SQLite reais
├─ benchmarks/
│  └─ Anonimizador.Benchmarks/         ← BenchmarkDotNet (console, não publicado)
├─ docs/
├─ Directory.Build.props               ← configurações comuns a todos os projetos
├─ Directory.Packages.props            ← versões centralizadas de pacotes
├─ .editorconfig
├─ global.json                         ← fixa o SDK 10 e escolhe a plataforma de testes
└─ Anonimizador.slnx
```

**Pastas físicas, sem pastas virtuais.** No disco, os projetos ficam em `src/`, `tests/` e `benchmarks/`,
porque `src/Directory.Build.props` aplica as configurações de pacote só ao que está em `src/`. Na solução
(`.slnx`), os projetos ficam direto na raiz, sem *solution folders*: com quatro projetos, as pastas virtuais
só acrescentariam um nível vazio na árvore do Visual Studio.

| Projeto | Papel | Publicado |
|---|---|---|
| `src/Anonimizador` | A biblioteca | Sim |
| `tests/Anonimizador.Tests` | Testes de unidade, vetores oficiais do FF1 e testes de propriedade; acessa partes internas via `InternalsVisibleTo`; roda em `net8.0` e `net10.0` | Não |
| `tests/Anonimizador.IntegrationTests` | Consultas em bancos reais, só pela API pública: SQL Server e PostgreSQL em contêineres (Testcontainers), SQLite em memória; roda em `net10.0`. Sem Docker, os dois primeiros são pulados localmente e falham na CI | Não |
| `benchmarks/Anonimizador.Benchmarks` | Medir o custo de FF1, da transformação e da varredura de texto livre | Não |

Um projeto de exemplos (`samples/`), consumindo apenas a API pública, fica para depois da v1.

### Arquivos da raiz

- **`Directory.Build.props`**: herdado por todos os projetos: `nullable`, warnings como erro, versão da
  linguagem, build determinístico.
- **`src/Directory.Build.props`**: só para projetos publicados: `PublicApiAnalyzers`, documentação XML,
  metadados do pacote, símbolos para SourceLink.
- **`Directory.Packages.props`**: *Central Package Management*; nenhum `.csproj` declara versão de pacote.
- **`.editorconfig`**: estilo de código e severidade de analisadores.
- **`global.json`**: ativa a *Microsoft.Testing.Platform* no `dotnet test`, exigida pelo xUnit v3 a partir do
  SDK 10, e fixa o SDK 10 (`10.0.100`, com `rollForward: latestFeature`), para o pacote não sair de um SDK
  mais novo por acaso.

## Testes

| Escolha | Motivo |
|---|---|
| **xUnit v3** | Padrão de fato em libs open source .NET; cada teste roda numa instância nova da classe; paralelismo ligado por padrão |
| **CsCheck** (linha 4.x) | Testes de propriedade em C# puro, com redução automática do caso que falha. A 5.x exige net10+, e os testes precisam rodar em `net8.0`, alvo da lib |
| **Microsoft.Testing.Platform** | Executor de testes atual da Microsoft; dispensa `Microsoft.NET.Test.Sdk` e `xunit.runner.visualstudio` |

No projeto de testes, `CA2007` e `CA1707` ficam desligadas: o xUnit pede que testes não usem
`ConfigureAwait(false)`, e os nomes de teste costumam usar sublinhado.

## Organização interna da biblioteca

Um único projeto, com camadas separadas por pasta/namespace. **A dependência só vai de cima para baixo**:
camadas de baixo não conhecem as de cima.

| Área | Responsabilidade | Visibilidade |
|---|---|---|
| Raiz | `AnonymizerBuilder`, `Anonymizer` (valor individual, texto livre e reader), `UnclassifiedPolicy`, `PersonalDataTypes`; sessão na v1.x | **Pública** |
| `Data` | Envolve o `DbDataReader`, aplica a decisão de cada coluna aos valores | `internal` |
| `Json` (v1.x) | Percorre o documento, aplica a classificação por caminho e monta a saída | `internal` |
| `Sessions` (v1.x) | Registro `substituto → original` e restauração | Sessão pública, registro interno |
| `Classification` | Regras em ordem de precedência (explícita → nome → texto livre → política) | Configuração pública, motor interno |
| `Detection` | Detectores por padrão e varredura de texto livre (`TextScanner`) | `internal` + interface pública de extensão (`ITextDetector`, `TextMatch`) |
| `Transformation` | Liga documento e criptografia: gera o substituto de um valor | `internal` + interface pública de extensão |
| `Documents` | Por tipo (CPF, CNPJ, telefone, e-mail, nome): normalizar, validar, calcular DV, reaplicar formato | `internal` |
| `Cryptography` | FF1 sobre AES, seleção por HMAC, derivação de subchaves | `internal` |
| `Resources` | Dicionários de nomes e domínios como recursos embutidos | — |

Consequências:

- Novos formatos de entrada da v1.x (JSON, CSV) entram como mais um "percorredor" ao lado de `Data`, sem
  alterar as camadas de baixo.
- **Subchave por tipo:** a chave mestra é derivada em uma subchave por tipo de documento, para que o mesmo
  número cifrado como CPF e como telefone use permutações independentes.

### `Documents`

Uma subpasta por tipo, cada uma com um `XxxFormat` estático (`TryParse` e `Format`) e um `ParsedXxx` com o
valor normalizado. `TryParse` nunca lança exceção por causa do conteúdo e recusa valores proibidos; `Format`
recalcula os verificadores e reaplica a representação original. Nenhum `ParsedXxx` sobrescreve `ToString()`.

| Subpasta | Conteúdo |
|---|---|
| `Formatting` | `TextLayout` (máscara, texto ou número, zeros à esquerda; guarda só os separadores), `Numerals` (caracteres ↔ numerais em base 10 e 36), `LetterCasing`, `TextNormalization` (chave sem acentos e em maiúsculas) |
| `CheckDigits` | `Modulo11`, comum a CPF e CNPJ |
| `Cpf` | Base de 9 numerais; proíbe dígitos todos iguais |
| `Cnpj` | Raiz de 8 posições em base 10 ou 36, ordem preservada, verificadores com valor ASCII − 48 |
| `Phone` | DDD validado; 7 dígitos finais cifrados, o resto preservado |
| `Name` | Partes (prenome, sobrenome, inicial, partícula, sufixo), caixa, acentos e sexo do prenome |
| `Email` | Parte local, domínio e sufixo; provedores públicos preservados; sufixo fora das listas vira `com`; estilo da parte local |

A cifra e a seleção por HMAC não entram aqui: a camada `Transformation` junta as duas pontas.

### `Transformation`

Um transformador por tipo, na subpasta do tipo (`Cpf`, `Cnpj`, `Phone`, `Name`, `Email`): `TryParse` do
documento → cifra ou seleção → `Format`. Todos implementam a interface pública `IValueTransformer`
(`Type` + `TryTransform(valor, ValueKind, out substituto)`), que também serve para tipos próprios do
consumidor. `TryTransform` devolve falso, sem lançar exceção, quando o valor não é do tipo; o que fazer
nesse caso é decisão das camadas de cima (classificação e política).

| Componente | Papel |
|---|---|
| `TransformerSet` | Recebe a chave mestra, cria os transformadores embutidos e registra os próprios por nome de tipo (sem diferenciar caixa). A chave mestra é zerada ao fim da construção; ficam só as subchaves |
| `HmacContexts` | Contextos de cada sorteio por HMAC (prenome, sobrenome por posição, dígitos, domínio). Fixados por valores dourados, como os rótulos de `KeyLabels` |
| `Phone/PhoneTweak` | Tweak do telefone: `DDD/início do assinante` em ASCII |
| `Cryptography/Keys/KeyRing`, `SecretKey` | Guarda a chave mestra e as subchaves de HMAC em arrays fixados na memória, zerados no descarte |
| `Cryptography/Fpe/Ff1Pool` | Instâncias de `Ff1` reutilizadas entre threads: cada operação pega uma livre (ou cria), usa e devolve |

Chaves da seleção: CPF, CNPJ (só a raiz, tweak vazio) e telefone usam FF1, que é bijetor; nome usa o nome
completo normalizado; e-mail usa a parte local inteira (sem a etiqueta) e, para o domínio corporativo, o
domínio inteiro.

Concorrência: todos os transformadores embutidos são seguros para várias threads (o FF1 via pool; o HMAC
não tem estado). O contrato foi escolhido na etapa 4 e será revisto com o uso real (sessão, lotes).

### `Classification`

Decide, só a partir do esquema e uma vez por resultado, o que fazer com cada coluna: transformar, varrer,
passar ou bloquear. Nenhum valor de linha é lido aqui; aplicar a decisão é papel do reader.

| Componente | Papel |
|---|---|
| `Columns/ColumnInfo` | Metadados de uma coluna (nome no resultado, origem, tipo CLR, identity, tamanho); nunca valores |
| `Columns/ColumnStorage` | Texto, inteiro (`ValueKind.Number`) ou outro, a partir do tipo CLR |
| `Columns/ColumnNameTokens` | Quebra nomes em partes: `snake_case`, `camelCase`, siglas, dígitos, sem acentos |
| `Rules/ColumnTarget`, `ColumnRule`, `ColumnRuleSet` | Regras explícitas por `schema.tabela.coluna`, `tabela.coluna` ou `coluna`; a mais específica vence |
| `Rules/InternalKeyGuard` | Identity, GUID e nomes de ID não passam pela heurística, salvo o nome de ID com um dado pessoal que a coluna comporta (`cpf_id`) |
| `Rules/ColumnNameHeuristic` | Tipo pelo nome da coluna, exigindo armazenamento compatível |
| `ColumnClassifier` | Aplica a precedência e devolve um `ColumnDecision` por posição |

Precedência: regra explícita → chave interna → nome (origem, depois alias) → varredura de texto → política
(`Pass`/`Block`, interna; vira `UnclassifiedPolicy` na API pública).

Origem e alias: a origem informada pelo provedor identifica a coluna, para resistir a aliases. O alias só
pode acrescentar proteção (uma regra de transformação ou a heurística), nunca retirá-la: `Ignorar` e
`Varrer` por alias não se aplicam quando há origem, e a proteção de chaves olha a origem, para que
`telefone AS id` continue anonimizado.

Sem origem, o nome no resultado pode ser um alias qualquer. Com `Block`, ele não libera a coluna: nome de ID,
`Ignorar` e `Varrer` não se aplicam; só o que o banco informa (identity, GUID, tipo de chave) e as transformações
valem. Com `Pass`, o nome vale, e `Cpf AS Id` sai em claro. O que cada provedor informa:

| Provedor | Origem | Schema |
|---|---|---|
| SqlClient | Só com `KeyInfo`; sem alias, vem só a tabela, e o nome no resultado é usado como o de origem | Não |
| Npgsql | Só com `KeyInfo`; a coluna de uma view tem a própria view como origem | Sim, com `KeyInfo` |
| SQLite | Por padrão; num `UNION`, só a do primeiro `SELECT` | Não |

Quando falta o schema, uma transformação para `schema.tabela.coluna` casa pela tabela e pela coluna; `Ignorar` e
`Varrer` com schema não casam, porque liberariam a tabela de mesmo nome em outro schema. Transformações de tipos
diferentes para a mesma tabela e coluna em schemas distintos são ambíguas, e a coluna é bloqueada com qualquer
política.

Uma decisão não guarda valores nem nomes de coluna, e o classificador pode ser usado por várias threads.

### `Data`

Aplica aos valores a decisão que `Classification` tomou a partir do esquema. É a fronteira por onde o dado
sai, e por isso é **fechada por padrão**: todo membro de `DbDataReader` que lê valor é sobrescrito, e um
teste de reflexão falha se o .NET acrescentar um novo.

| Componente | Papel |
|---|---|
| `ColumnSchema` | `GetColumnSchema()` → `ColumnInfo[]`; sem esquema do provedor, só nome e tipo CLR (a classificação ainda vale pelo nome) |
| `ValueCodec` | Valor CLR ↔ texto para os transformadores: texto como `ValueKind.Text`, inteiros e `decimal` sem casas como `ValueKind.Number`; volta pelo tipo original, com verificação de faixa |
| `ReaderContext` | Classificador e varredura compartilhados pelos readers de um anonimizador; encerrado no descarte dele |
| `AnonymizingDataReader` | Classifica a cada resultado e calcula cada valor uma vez por linha |

Por ação: `Pass` vai direto ao reader original (inclusive os getters tipados); `Block` devolve `DBNull` sem
ler o original; `Transform` usa o primeiro transformador que aceitar o valor; `Scan` passa pelo
`TextScanner` (ver `Detection`). Metadados e tipos CLR passam intactos.

Com `Block`, um valor que nenhum transformador aceita vira sempre `DBNull`, sem varredura: ela só troca o que
detecta, e bastaria a consulta juntar um e-mail ao nome para o resto sair em claro. Com `Pass`, o texto recusado
passa pelo `TextScanner` e sai com as trocas, se houver, e o resto como está; se o valor não é texto, passa como
está (decisão provisória). Texto vazio ou só com espaços passa nas duas. Um valor
aceito cujo substituto não cabe no tipo da coluna (um CPF válido numa coluna `int`) sai como `DBNull`, para que
um documento válido nunca saia intacto. As regras ficam em
`AnonymizingDataReader.Transform`, `BlocksRefused` e `Refused`.

### `Detection`

Varredura das colunas `Scan` e de `Anonymizer.AnonymizeText`. **Detectar é achar o trecho; substituir é do
transformador**: o detector devolve só posições (`TextMatch`) e o `IValueTransformer` do mesmo tipo gera o
substituto com `ValueKind.Text`. Assim o CPF de uma `observacao` vira o mesmo CPF fictício da coluna `cpf`,
no formato do trecho.

| Componente | Papel |
|---|---|
| `Patterns/DocumentPatterns` | `[GeneratedRegex]` de CPF, CNPJ numérico, CNPJ alfanumérico e telefone, com os limites de palavra em *lookarounds* de tamanho fixo |
| `Detectors/PatternDetector` | Base dos embutidos: padrão de forma + `XxxFormat.TryParse` do tipo (só devolve trechos válidos) |
| `Detectors/CpfDetector`, `CnpjDetector` | Com e sem máscara; verificadores conferidos; alfanumérico exige uma letra e não aceita letra ou dígito colado |
| `Detectors/EmailDetector` | Sem regex: parte de cada `@` e se expande para os dois lados (linear em textos longos sem `@`) |
| `Detectors/PhoneDetector` | DDD obrigatório, `+55`/`55` opcional; sem separador, só o celular de 11 dígitos |
| `ITextScanner`, `TextScanner` | Junta os candidatos de todos os detectores, resolve a sobreposição e monta o texto |

Limites de palavra: um número não pode ter dígito colado nem um separador (`. / -`) seguido de dígito antes
ou depois; letra colada antes de número é aceita (`CPF12345678909`). Sobreposição: vence o trecho que começa
antes; no empate, o mais longo; no empate, CNPJ → CPF → e-mail → telefone → detectores próprios (na ordem de
registro). Um trecho que o transformador recusa fica como está e libera a posição. Texto sem dígito nem `@`
não passa pelos embutidos, e sem nenhuma troca a mesma instância volta.

Custo medido (`ScanBenchmarks`, *job short*): ~26 ns para 1 KB sem dígito, ~16 µs para 1 KB de números que
não são documento, ~72 µs para 1 KB com nove documentos; 64 KB em ~4 ms e 1 MB em ~67 ms (linear).

### API pública (raiz)

```csharp
using var anonymizer = new AnonymizerBuilder()
    .UseKeyFromEnvironment("ANONIMIZADOR_CHAVE")       // Base64 de ao menos 32 bytes; ou UseKey(bytes)
    .TransformColumn("dbo.Clientes.doc", PersonalDataTypes.Cpf)
    .IgnoreColumn("observacao_interna")
    .ScanColumn("Pedidos.comentario")
    .WithUnclassifiedPolicy(UnclassifiedPolicy.Pass)
    .AddTransformer(meuTransformador)                  // IValueTransformer próprio
    .AddDetector(meuDetector)                          // ITextDetector próprio, somado aos embutidos
    .Build();

anonymizer.TryAnonymize("123.456.789-09", PersonalDataTypes.Cpf, out string? cpf);
string texto = anonymizer.AnonymizeText("CPF 123.456.789-09, e-mail maria@gmail.com");
using DbDataReader reader = anonymizer.Wrap(command.ExecuteReader());
```

| Tipo | Contrato |
|---|---|
| `AnonymizerBuilder` | Uso único: `Build` zera a cópia da chave (em memória fixada) e encerra o builder, mesmo se falhar. Erros de coluna e de tipo próprio aparecem na hora (`ArgumentException`); os que dependem do conjunto (chave, tipo pedido por regra) no `Build` (`InvalidOperationException`) |
| `Anonymizer` | Seguro para várias threads; `Dispose` zera as subchaves e faz os readers criados por ele lançarem `ObjectDisposedException` |
| `Wrap` | Devolve um `DbDataReader` (o tipo concreto é interno) dono do reader original |
| `AnonymizeText` | A mesma varredura das colunas `Scan`; sem troca, devolve a mesma instância |
| `ITextDetector`, `TextMatch` | Detector próprio devolve só posições; o tipo precisa ter transformador (conferido no `Build`); trecho fora do texto ⇒ `InvalidOperationException` |
| `UnclassifiedPolicy` | `Pass` (padrão) ou `Block`, mapeada para o `UnclassifiedBehavior` interno |
| `PersonalDataTypes` | Nomes dos tipos embutidos: `cpf`, `cnpj`, `phone`, `email`, `name` |

Mensagens de exceção e `ToString()` nunca mostram valores nem a chave. Exceções do próprio provedor não
passam pela biblioteca.
