# ParallelMe Flutter

Comando para definir o caminho da URL da API: flutter run -d chrome --web-port=5173 --dart-define=PARALLELME_API_BASE_URL=https://apipm.parallelme.com.br/apipm/


O primeiro fluxo usa o design Deep Cosmos em português do Brasil. Inclui acesso,
cadastro, confirmação de e-mail, recuperação de senha, Meu Multiverso, realidades,
histórias, memórias, notificações no app, primeiros passos e aceite de documentos.

Dentro de uma realidade, abra **Bifurcações** para registrar uma decisão e
comparar duas alternativas. A partir de uma alternativa, crie uma ação prática
em **Missões Reais**. A área de missões também permite cadastrar missões
independentes, acompanhar etapas e agendar lembretes.

## Rodar com a API

Na pasta `frontend/parallelme`, com Flutter 3.47 ou superior e Dart 3.14 compatível:

```bash
flutter pub get
flutter run --dart-define=PARALLELME_API_BASE_URL=https://api.seu-dominio.com.br
```

Use a origem da API com HTTPS, sem acrescentar `/api`. Para Web no mesmo domínio,
o endereço é opcional e os caminhos `/api/*` são atendidos pela mesma origem.
Se a aplicação Web e a API usarem origens diferentes, configure a API com
`FlutterWeb__Origens__0` igual à origem do Flutter Web, incluindo a porta, quando
aplicável. Por exemplo, para rodar Web local apontando para uma API HTTPS com
certificado confiável:

```bash
flutter run -d chrome --web-port=5173 \
  --dart-define=PARALLELME_API_BASE_URL=https://api.seu-dominio.com.br
```

Configure `FlutterWeb__Origens__0=http://localhost:5173` no processo da API.
Para Web publicada em outro domínio, informe a origem HTTPS da aplicação.
A configuração de versão enviada nos aceites é `PARALLELME_APP_VERSION`.

### Android e iOS

- **Emulador Android**. Com a API do VAIO disponível em HTTP na porta 5110,
  execute `flutter run -d <id-do-emulador> --dart-define=PARALLELME_API_BASE_URL=http://10.0.2.2:5110`.
  O manifesto permite rede em todos os builds. O arquivo de rede do build
  debug libera HTTP apenas para localhost, 127.0.0.1 e 10.0.2.2.
- **Android para distribuição**. Defina o ID definitivo via propriedade
  Gradle `parallelmeApplicationId` ou pela variável
  `ORG_GRADLE_PROJECT_parallelmeApplicationId`. Para assinar, crie
  `android/key.properties` com `storeFile`, `storePassword`, `keyAlias` e
  `keyPassword`. O caminho relativo do keystore é resolvido em `android/`.
  O build release usa essa assinatura quando configurada.
- **iOS**. No Mac, crie `ios/Flutter/Local.xcconfig` com
  `PARALLELME_BUNDLE_ID = seu.identificador` e
  `PARALLELME_DEVELOPMENT_TEAM = SEU_TEAM_ID` para identificar e assinar o
  aplicativo no Xcode. Para dispositivos, use uma origem HTTPS com
  certificado confiável e acessível pela rede do aparelho. O simulador
  usa o localhost do Mac, portanto uma API em outro computador precisa
  de um endereço acessível pelo Mac.

Ambas as plataformas mantêm `com.example.parallelme` como identificador
de desenvolvimento até que o identificador definitivo seja configurado.

### Homologação local da V1 no Windows

Com os SDKs Flutter e .NET 10, o SQL Server local e a chave JWT de desenvolvimento
já configurados, execute na raiz do repositório pelo PowerShell:

```powershell
.\scripts\Iniciar-HomologacaoV1.ps1
```

Abra `http://127.0.0.1:5110` depois que o comando confirmar a prontidão.
O launcher serve o build de depuração e a API no mesmo endereço. O app usa
essa origem automaticamente. A IA local é simulada e os pagamentos usam o
gateway simulado da API. Use `-InstanciaSql`, `-Banco ParallelMe_Test` e
`-Porta` para substituir os padrões, se necessário.

O comando verifica o banco sem aplicar migrações. Se o esquema estiver
incompleto, use o [diagnóstico SQL](../../database/homologacao/Verificar_Esquema_Para_Flutter.sql)
para localizar os objetos ausentes. Os objetos de personalidade vêm do
[script 059](../../database/059_Personalidades_Conversas_IA.sql).

### Modo demonstrativo de IA em produção

O modo demonstrativo é opcional. Ative-o na configuração da API de produção
com a variável de ambiente `IA__DemonstracaoProducao__Habilitada=true` ou
acrescente esta seção ao `appsettings.Production.json`:

```json
{
  "IA": {
    "DemonstracaoProducao": {
      "Habilitada": true
    }
  }
}
```

Se o arquivo já tem uma seção `IA`, inclua `DemonstracaoProducao` nessa seção.
Reinicie a API e publique o Flutter desta revisão para exibir **Modo
demonstrativo** na conversa. Entre com uma conta que tenha uma realidade
ativa e créditos disponíveis. Envie uma mensagem e reabra a conversa para
ver a identificação **Demonstração do Eu Paralelo** no histórico.

A API gera as respostas de exemplo e as sugestões de realidade localmente,
com zero tokens de provedor. O fluxo usa as permissões, os limites, a cota
de anexos e os créditos de uso do plano que já existem no ParallelMe. Os
anexos seguem o processamento local já usado pela simulação. A versão
demonstrativa usa exemplos de conversa, ainda que a mensagem tenha um anexo.

Para desligar, defina a variável como `false` e reinicie a API. Para
homologar no Windows, use `IA__SimulacaoLocal__Habilitada` em
`Development`, como no roteiro anterior. O novo modo usa o esquema SQL
existente.

### Conversa real de texto

A API libera o modo **IA real · OpenAI** no Flutter quando
`IA__ConversaReal__Habilitada=true` e `OpenAI__ApiKey` está configurada como
segredo no servidor. A demonstração tem precedência enquanto estiver ativa.
Ao decidir usar a OpenAI em produção, defina
`IA__DemonstracaoProducao__Habilitada=false` e reinicie a API com a configuração
de conversa real.

O modo real usa os modelos e créditos do plano existentes no banco. O chat
real recebe texto. A opção de anexar imagem ou PDF aparece nos modos de
simulação e demonstração.

O cliente consulta o modo ao abrir a conversa e informa o modo esperado no
envio e na regeneração. Se o servidor trocar de modo, ele pede que o usuário
revise a conversa antes de reenviar. O envio real fica desativado por padrão.

### Modo de IA pelo painel administrativo

Aplique `database/127_Modo_Conversas_IA_Painel.sql` uma vez em cada banco de
destino. O script cadastra a permissão `IA.GERIR_MODO_CONVERSA` e a concede ao
perfil ativo `ADMIN_GERAL`, quando esse perfil existe na instalação.

Em Produção, abra **Minha conta → Painel administrativo → Modo da IA das
conversas**. A tela mostra o modo efetivo, a origem da configuração e se a
chave da OpenAI está configurada. Use **Alterar modo da IA** para escolher
**Desativada**, **Demonstração** ou **IA real** e registrar o motivo.

Após a primeira alteração pelo painel, a API lê a escolha do banco nos
próximos envios. Até lá, usa a configuração do servidor. A troca pelo painel
também vale para a criação assistida e para a geração de texto do assistente
de suporte, quando ele estiver habilitado. Para liberar **IA real**, mantenha
`OpenAI__ApiKey` configurada no servidor. A seleção de **IA real** permite
chamadas faturáveis à OpenAI. Em `Development`, vale a configuração local.

### Flutter Web e API no mesmo endereço

Gere o Web com `flutter build web`, sem definir `PARALLELME_API_BASE_URL`.
Configure `FlutterWeb__DiretorioBuild` no processo da API com o caminho
absoluto da pasta gerada `build/web`. A raiz HTTPS do serviço vai servir
o Flutter, e o aplicativo usará `/api/*` na mesma origem. A configuração
deve apontar somente para os arquivos publicados pelo Flutter.

Para homologação, use `ConnectionStrings__ParallelMe` com o banco
`ParallelMe_Test` ou `ParallelMe_Dev` e configure as credenciais da API
no ambiente do servidor. Confirme `GET /health/live` e `GET /health/ready`
antes de abrir o app. Se a prontidão falhar por incompatibilidade de esquema,
execute `database/homologacao/Verificar_Esquema_Para_Flutter.sql` nesse banco
com a conta da API para ver quais objetos ou colunas faltam.

Valide o acesso com uma conta de homologação, crie uma realidade, grave
uma história e uma memória e abra a conversa em simulação. Saia e entre
de novo para conferir que os registros vieram do SQL Server. Use a
integração simulada de pagamentos que a API registra neste ciclo.

## Integração

- O cadastro busca as regras de idade e senha e os termos vigentes. A confirmação e a recuperação dependem da entrega de e-mail configurada no backend.
- A sessão é mantida em memória durante o uso do app, com renovação pela API. Ao fechar ou recarregar o app, entre novamente.
- A capacidade de realidades e a visibilidade dos registros são determinadas pela API. As edições de histórias e memórias usam a versão devolvida pelo backend.
- Notificações são exibidas no app. A entrega de push precisa de integração de plataforma. O login e o vínculo de conta com Google e Apple ficam para o fim da V2.
- As telas de decisões e missões usam as rotas existentes de bifurcações, alternativas, revisões, missões, etapas e lembretes. Os lembretes exibem o horário local e são enviados à API em UTC.

## Conversas com IA em desenvolvimento

Execute o backend da mesma branch do chat Flutter com
`ASPNETCORE_ENVIRONMENT=Development` e `IA__SimulacaoLocal__Habilitada=true`.
O Flutter habilita o envio após confirmar a simulação na API e envia os pedidos
em modo exclusivo de simulação. A API também confirma esse modo antes de
reservar créditos ou chamar um provedor.

O simulador usa respostas fixas para percorrer o fluxo de conversa sem chave da
OpenAI. Ele ainda usa o catálogo de modelos e as regras de saldo internas do
ParallelMe, então use dados e uma conta de desenvolvimento com créditos.

Abra uma realidade e entre em **Conversas com IA**. As memórias consultadas
aparecem junto às respostas quando a API registra sua utilização. Bloquear uma
memória afeta respostas futuras daquela conversa.

Em **Ferramentas da realidade → Avatares privados**, a galeria mostra os
avatares da sua conta naquela realidade. A criação depende da configuração
do provedor de imagens, de uma foto de perfil e da autorização no formulário.
O custo em créditos é informado pela API antes do envio.

## Participantes e convites

Em uma realidade, abra **Participantes** para ver os papéis e os acessos.
Em **Ferramentas da realidade → Chat entre participantes**, você pode iniciar
um chat direto ou criar um grupo com pessoas da mesma realidade. A sala
permite enviar mensagens, atualizar a leitura e carregar mensagens anteriores.
Abra **Membros do chat** para sair ou, se administrar o grupo, adicionar e
remover membros. As ações usam a API de chats da realidade e precisam do
esquema do script 101 já aplicado no SQL Server.

O proprietário pode alterar papéis, remover acessos, enviar ou revogar
convites e consultar o histórico. A API registra os convites na fila de e-mail.
A entrega usa a configuração de e-mail transacional do backend.

Para responder a um convite, entre na conta do endereço convidado, abra
**Responder convite** no **Meu Multiverso** e cole o código recebido por e-mail.
As solicitações de transferência de propriedade aparecem em **Participantes →
Transferências** para o proprietário que solicitou e para o destinatário.
A transferência depende do aceite e da capacidade disponível na conta do
destinatário.

## Pesquisa, configurações e lixeira

Em uma realidade ativa, abra **Pesquisar nesta realidade**. A busca aceita
palavras-chave em histórias, memórias ou conversas, com filtros por categoria,
período e visibilidade. Os resultados respeitam as permissões da conta. Quando
a palavra aparece numa conversa, a tela abre na ocorrência mais recente entre
as mensagens acessíveis e permite voltar às mensagens recentes.

O proprietário pode abrir **Configurações** para alterar nome, descrição,
categoria, ícone e cor, inativar ou reativar a realidade e enviá-la à lixeira.
No **Meu Multiverso**, use **Mostrar inativas** para encontrá-las e **Lixeira de
realidades** para recuperar uma realidade antes do prazo indicado pela API.
A recuperação e a reativação dependem de uma vaga disponível na conta.

## Perfil, preferências e segurança

Em **Minha conta**, abra **Editar perfil** para atualizar nome, sobrenome e data
de nascimento. Em **Preferências**, escolha o tema, contraste, tamanho do texto,
movimento reduzido e formatos exibidos de data e hora. As opções são salvas na
conta e carregadas no login e ao atualizar o resumo da conta.

Em **Segurança da conta**, você pode trocar a senha, confirmar um novo e-mail
com o código recebido ou revisar e encerrar sessões. Após uma troca confirmada
de senha ou e-mail, a API encerra as sessões da conta e o Flutter volta ao
login. O envio do código depende do e-mail transacional configurado na API.

A opção **Foto de perfil** permite escolher, visualizar, trocar ou remover
uma imagem PNG ou JPEG de até 2 MB e 4096 pixels por lado. Em **Preferências**,
o fuso pode acompanhar o dispositivo ou usar uma zona IANA salva na conta.
Essa escolha se aplica à exibição de horários e ao agendamento de lembretes.

Para gerenciar o autenticador, abra **Segurança da conta → Autenticação em
duas etapas**. A API precisa de `Seguranca__Totp__Chave` configurada com uma
chave de 32 bytes em Base64. O QR é gerado no Flutter. Os códigos de
recuperação ficam disponíveis na tela após a ativação ou a geração de novos
códigos e devem ser guardados pelo titular.

Em **Minha conta → Privacidade e LGPD → Exportar meus dados**, confirme a senha
para autorizar o acesso nesta sessão. Escolha a seção e, quando aplicável, a
página para salvar o JSON. A tela mostra a validade da autorização e permite
revogá-la.
