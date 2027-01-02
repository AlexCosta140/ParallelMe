# Revisão da experiência do usuário para a primeira homologação

A primeira sessão deve permitir entrar, criar uma realidade, registrar uma história ou memória e abrir uma conversa. A unidade de acompanhamento é a jornada concluída. Uma lista, um filtro e o detalhe de um item podem pertencer à mesma jornada.

## Mapa de jornadas

| Jornada | Base documental | Essencial para a v1 | Onde agrupar | Situação no código e aceite |
| --- | --- | --- | --- | --- |
| Entrar e iniciar | Doc. 01, Ato I. Doc. 02, §2. | Cadastro, confirmação, entrada, recuperação, primeiros passos e aceites. | Conta reúne perfil e preferências depois da entrada. | Conferir cadastro com e-mail de homologação, entrada, recuperação e retorno ao Multiverso. |
| Criar realidade | Docs. 01, Atos II e III, 02, §3.1, e 06, §§2.1–2.2. | Multiverso, lista de realidades, formulário e abertura da realidade criada. | Identidade visual e categoria no formulário. Gestão, inativas e lixeira em contexto do Multiverso. | O editor salva em `POST /api/vidas`. O Multiverso abre a realidade retornada e atualiza a lista. Conferir capacidade e sessão de uma conta nova. |
| Registrar história | Doc. 02, §4.1. Doc. 06, §2.2. | Lista, criação, detalhe, edição e histórico. | Categorias no cabeçalho da lista. Anexos, versões e capa no detalhe. Linha do tempo como consulta complementar. | O atalho de Histórias está em destaque na realidade. Conferir criação, volta à lista, edição e histórico. |
| Registrar memória | Docs. 01, Ato IV, e 02, §4.2. | Lista, criação, detalhe, edição e visibilidade. | Classificação, importância e privacidade no editor. Sugestões surgem no contexto da conversa quando disponíveis. | A entrada está em destaque na realidade. Conferir gravação, visibilidade por papel e recuperação da memória no chat de homologação. |
| Conversar com o Eu Paralelo | Docs. 01, Ato IV, 02, §§4.3 e 5.1, 03 e 06, §2.2. | Lista de conversas, abertura, envio, histórico e memórias usadas pela resposta. | Preferências e ações do chat na própria conversa. | O Flutter exige que o backend confirme o modo de simulação para habilitar envio. Validar criação, envio, resposta, histórico e controles de memória com o simulador do backend antes de usar um provedor pago. |
| Participar e administrar uma realidade | Doc. 02, §§3.2–3.4. | Participantes, convites, papéis, transferência e exclusão em etapas. | **Ferramentas da realidade → Participantes / Configurações**. Lixeira de realidades na home. | A organização mantém as condições existentes de proprietário e estado ativo. Conferir com proprietário, editor e leitor em contas distintas. |
| Buscar e consultar anexos | Doc. 02, §6. | Busca por palavras-chave, anexos no registro e cotas. | Busca, linha do tempo e lixeira de registros em **Ferramentas da realidade**. | Busca e anexos possuem rotas Flutter. Conferir resultados com papéis distintos e cota no backend. A V1 antecipa a consulta do Acervo do Multiverso por realidade e formato. Alertas de cota abrem a tela de consumo. |
| Explorar uma decisão e agir | Doc. 01, Atos V–VI. Doc. 02, §5.2. | Bifurcação, comparação de alternativas e missão real. | Bifurcações na realidade. Missões no acesso global. Etapas e lembretes no detalhe da missão. | As telas existem. Conferir a distinção entre hipótese e ação, da alternativa à missão. |
| Conta, segurança, privacidade e acesso | Doc. 02, §§2 e 8. Doc. 04. | Perfil, ajustes de acessibilidade, segurança, consentimentos e direitos LGPD. | **Minha conta**, com seções Segurança e Privacidade. | Conferir 2FA, reautenticação para dados e exclusão, uso por teclado e escala de texto. A V1 usa acesso por e-mail em Android, iOS e Web. Login e vínculo de conta com Apple e Google ficam para o fim da V2. |
| Ajuda e comunicações essenciais | Doc. 02, §7. Docs. 04–05. | Ajuda, chamado, seus anexos, mensagens e status. Alertas transacionais e críticos. | Histórico e anexos no chamado. Preferências aplicáveis em Notificações. | Conferir abertura, resposta e mudança de status. E-mail e push dependem de configuração ou integração de entrega. |
| Plano e operação | Docs. 03 e 05 e decisão posterior no chat. | Informações do plano, capacidade, créditos e operações administrativas por papel. Pagamentos em simulação neste ciclo. | Plano em Minha conta. Administração em área própria com acesso restrito. | Conferir as regras de saldo/capacidade e operações no provedor fake antes de qualquer transação real. |

## Diferenças em relação ao protótipo e à narrativa

- A Home atual usa navegação lateral ou inferior, ilustração orbital e cartões com rolagem. O palco do protótipo v3.16 ainda pede avatar articulado, portais pulsantes, telemetria e painéis recolhidos. A primeira homologação usa a Home Flutter existente para exercitar os fluxos. A simplificação dentro da realidade dá prioridade ao conteúdo conforme o padrão híbrido do Doc. 06 §2.2, com atalhos e um grupo expansível.
- A criação manual já tem formulário. A jornada completa de criação assistida, com biografia e personalidade geradas, precisa de validação separada conforme o Doc. 01, Ato III. O Multiverso destaca a entrada para a primeira realidade quando há vaga. A entrevista do Ato I é opcional. Depois de responder, a tela **Seu ponto de partida** deixa escolher o que levar à descrição do editor manual ou ao cenário da simulação. O aceite integrado deve percorrer as duas opções e conferir a abertura da realidade criada.
- O compartilhamento por cópia congelada faz parte do cenário do Doc. 01, Ato V. A decisão do Extra trata das subdivisões de consulta e histórico do público em torno desse fluxo.
- A integração e o aceite da v1 exigem demonstração de autorização, persistência e recuperação na API. A experiência local de simulação serve para revisar navegação, textos e hierarquia visual.

## Triagem da rodada de telas para membros (PR #150)

| Conjunto encontrado | Decisão sugerida |
| --- | --- |
| Canais, tipos, categorias e histórico de notificação no app, por e-mail e push | Escopo já documentado para **v2+** (§9). A V1 antecipa a consulta de alertas de prioridade alta e crítica na caixa de entrada, com filtro de leitura. Também antecipa cinco telas de preferências no aplicativo e cinco de e-mail: resumo, tipos, categorias, detalhe de preferência e histórico. A entrega de push ainda requer integração de plataforma. |
| Compartilhamentos de conversa enviados e recebidos, público e histórico | A V1 antecipa acesso direto às caixas de conversas recebidas e enviadas, com seleção entre cópia e acesso contínuo. A avaliação dos painéis detalhados de distribuição e histórico segue registrada no **Extra**. |
| Contas externas vinculadas, provedor e detalhe de vínculo | Agrupar em **Minha conta → Segurança**. Revisar o histórico detalhado de vínculos no **Extra**. |
| Dispositivos de push | Associar à central ampliada e à integração da plataforma. Manter alertas críticos de novo dispositivo no escopo de segurança da v1. |
| Histórico de aceites | Agrupar em **Privacidade** junto aos documentos e consentimentos. |
| Histórico e anexos de chamados | Agrupar no detalhe do chamado, pois são parte do suporte previsto. |
| Prazos de SLA visíveis ao usuário no detalhe | Revisar no **Extra** junto às regras operacionais do Doc. 05. |
| Avaliação do atendimento | Antecipada do §9 para a V1. O detalhe oferece avaliação para chamados resolvidos ou encerrados, conforme elegibilidade da API. |

A V1 também antecipa a exportação de conversas para arquivo, com acesso pela sala e pela lista de conversas próprias. Outros recursos já documentados para v2 incluem pesquisa semântica, assistente de suporte, idiomas adicionais, voz em tempo real e vídeo. A proposta é mantê-los fora do roteiro de aceite da v1. O código existente fica disponível para essa evolução.

## Colaboração privada na V1

- Na realidade, abra **Chat entre participantes**. O chat direto reutiliza a conversa ativa mais recente da dupla naquela realidade. O grupo tem sua própria lista de membros. Quem entra no grupo só recebe mensagens posteriores à entrada.
- A sala atualiza as mensagens enquanto estiver visível, e o indicador de mensagens não lidas acompanha a leitura entre dispositivos. Na lista de chats, o indicador é atualizado ao voltar da conversa ou ao tocar em **Atualizar chats**.
- Histórias e memórias compartilhadas oferecem comentários com respostas, edição, exclusão pelo próprio autor e moderação pelo proprietário da realidade. Participantes com papel de leitor podem consultar a discussão.
- Na homologação, use duas contas para abrir o mesmo chat direto, conferir a contagem de novas mensagens e validar convites e remoções de um grupo. Repita a publicação de um comentário em uma história e em uma memória. Passe cada registro para privado e confira o bloqueio da discussão.
- Antes de publicar a API, aplique os scripts pendentes na ordem 091 (pré-requisito do chat), 097 (comentários), 101 (chat) e 129 (leitura e reutilização do chat direto). Esse conjunto aceita o banco de produção `db_a0c00f_parallelme` e pode ser reaplicado.

## Central de Controle na V1

A Central de Controle do Multiverso reúne o Pulso do Dia, o resumo semanal, o acervo de arquivos e a biblioteca privada das realidades ativas. O pulso e o resumo ordenam as realidades pela atividade do período e sinalizam consultas indisponíveis. A Home mantém a busca e o acesso a Criar e registrar. Os atalhos de escrita e conversa exigem ao menos uma realidade ativa com acesso de edição. A criação de missões continua disponível nesse menu.

A Home mostra até seis portais e oferece o atalho para a última realidade ativa aberta na sessão, quando ela ainda consta na lista autorizada. **Explorar realidades** abre a lista da API com filtros por nome e vínculo, e pode incluir as inativas. O aceite deve cobrir uma conta com mais de seis realidades, um convite aceito e a remoção de acesso a uma realidade compartilhada.

**Atividade recente** antecipa o feed da Central de Controle. Ele reúne até 20 histórias, memórias e marcos visíveis das realidades ativas nos últimos sete dias, com filtros por tipo e abertura direta em consulta. O roteiro integrado deve confirmar a visibilidade entre papéis e o aviso quando uma realidade não puder ser consultada.

**Próximos marcos** reúne até 20 marcos a partir de hoje, por ordem de data, nas realidades ativas em que a API permite a consulta. A tela abre o detalhe do calendário e sinaliza quando a lista está incompleta.

A **Agenda de missões** da Central de Controle antecipa a consulta unificada dos próximos prazos, das missões vencidas e dos lembretes pendentes. Cada lista abre o detalhe já usado em Missões Reais e se atualiza quando o usuário retorna.

**Colaboração** reúne os atalhos de participantes e convites por realidade ativa na Central de Controle. A lista indica o papel devolvido pela API, destaca os convites nas realidades próprias e volta a consultar os acessos ao retornar das telas de gestão.

## Simulador Quântico na V1

O ponto de entrada **Simulador Quântico** no Multiverso reúne a criação assistida de uma realidade e a consulta ou comparação de bifurcações de realidades ativas. A criação assistida usa a simulação local e respeita a disponibilidade de vagas. O papel retornado pela API determina quais ações de edição são oferecidas. O aceite deve verificar a criação, o retorno à realidade criada e a consulta por um leitor.

## Apresentação guiada na V1

Em **Primeiros passos → Abrir apresentação guiada**, o usuário pode avançar ou voltar pelas etapas devolvidas pela API. A conclusão explícita e o pulo das etapas opcionais permitidas são registrados na conta. Reabrir a apresentação começa pela próxima etapa pendente, ou pela primeira para revisão quando todas já foram concluídas ou puladas.

## Situação de fechamento da V1

Na revisão das sete áreas essenciais do Doc. 02, a entrada do Simulador Quântico foi uma lacuna de tela confirmada e recebeu implementação nesta rodada. As outras jornadas principais têm telas existentes no inventário acima. O fluxo de criar uma realidade privada independente a partir de uma alternativa (§5.2) já registra o vínculo na API. A homologação deve confirmar a permissão da origem, a gravação do vínculo e a independência dos registros. A homologação deve confirmar também o roteiro de apresentação inicial, o envio simulado de anexos, as regras por papel e as notificações essenciais. O inventário de telas não equivale a aceite funcional.

**Criar realidade a partir da alternativa** abre uma revisão em Bifurcações e reutiliza o editor de realidades. O editor recebe o título e a consequência como sugestões editáveis. A API aplica os limites de criação da conta. O fluxo cria uma realidade privada com registros próprios. A criação grava o vínculo com a origem na mesma transação. A tela **Sobre esta realidade** oferece a tela **Origem da realidade** ao proprietário. O nome e o atalho da origem aparecem para quem criou a alternativa e ainda tem acesso à realidade ativa. Aplique o [script 125](../database/125_Origens_Alternativas_Realidades.sql) no banco antes de iniciar esta versão da API.

## Homologação de personalidades, chat e Multiverso

- **Personalidade.** Em uma conta de homologação, configure valores diferentes para conta, realidade e conversa. Confirme no seletor qual nível está em uso. Remova a configuração da conversa, da realidade e da conta, nessa ordem. Confirme a herança de cada nível após reabrir a tela.
- **Chat simulado.** Com saldo de desenvolvimento, envie texto com um PNG, JPEG ou PDF de até 1 MiB. Confira o registro do formato e tamanho no histórico e tente enviar um arquivo com extensão aceita e assinatura incompatível. Aplique o [script SQL 126](../database/126_Anexos_Privados_Conversas.sql). Após reabrir o histórico, confirme que o autor pode baixar o arquivo e que um destinatário de acesso contínuo ou cópia não recebe o botão nem consegue baixar. Verifique a cota antes e depois e repita com uma conta sem espaço. A simulação registra formato e tamanho e, em PNG/JPEG, inclui as dimensões extraídas do cabeçalho. O autor pode visualizar as imagens no histórico e abrir PDFs no leitor nativo do Android/iOS. Na simulação local, o autor pode abrir **Ler texto do PDF** e consultar um trecho de até três páginas com texto incorporado. O texto é extraído sob demanda e não entra automaticamente no prompt ou histórico. PDFs digitalizados dependem de OCR, e a interpretação visual segue pendente.
- **Multiverso.** Crie uma realidade com a simulação, crie outra a partir de uma alternativa e confira **Sobre esta realidade → Origem da realidade**. Em contas distintas, percorra convites, papéis e transferência, remova um acesso à origem e confirme que seu nome e atalho não são mais exibidos. Como proprietário, solicite exclusão e restaure dentro do prazo da lixeira. Aplique o script SQL 125 antes desse roteiro se o banco ainda não tiver o esquema.

**Anexos da conversa** abre uma lista paginada para o autor, com filtros de imagem e PDF. O detalhe dá acesso à mensagem original, à prévia, à leitura de texto e ao download conforme o formato. Antes de enviar um anexo, o autor pode revisar a mensagem e voltar ao rascunho.

Em **Anexos da conversa**, **Buscar anexos** pesquisa parte do nome no servidor e pode ser usado junto com o filtro de imagens e PDFs. Em **Texto do PDF**, **Buscar no texto extraído** encontra linhas que contêm o termo informado. O roteiro de homologação deve incluir um anexo fora da primeira página, combinação de filtros, resultado vazio e o acesso com uma segunda conta.

A tela **Sinalizar resposta da IA** abre um chamado de suporte com a referência da resposta e o relato escrito pelo usuário. O conteúdo da conversa e os anexos ficam fora do chamado, a menos que o usuário inclua informações no próprio relato.

## Ajustes nas jornadas da primeira sessão

- Quando há documentos pendentes, o Multiverso abre diretamente a revisão de termos. Ao voltar, o app recarrega a situação do aceite da conta.
- O cartão **Primeiros passos** continua na Home enquanto houver etapas por concluir ou pular. O indicador usa o progresso informado pela API, inclusive quando só restam etapas opcionais.
- Depois que a API registra a primeira conversa, **Primeiros registros** passa a oferecer **Ver minhas conversas**. Voltar antes da criação mantém o convite inicial.
- Se uma regeneração falhar, o texto e o arquivo de uma nova mensagem em rascunho continuam disponíveis na conversa. Ao interromper o envio de uma nova mensagem, o editor restaura o texto e o arquivo para revisão.

Na homologação da primeira sessão, confirme o desaparecimento do aviso após o último aceite, a revisão de uma etapa opcional e a reabertura da conversa recém-criada pelo histórico. Confira também a preservação do rascunho quando a regeneração retorna uma falha definitiva.

## Assistente de ajuda antecipado para a V1

Em **Central de Ajuda → Assistente de ajuda**, o usuário escreve uma pergunta, escolhe até três artigos publicados e consulta um trecho relacionado com acesso ao artigo de origem. A busca local compara palavras sem considerar acentos. Se não houver correspondência, o resultado oferece acesso ao formulário de chamado. A pergunta permanece na consulta e não é incluída automaticamente no chamado. A API local usa a base de artigos existente e não precisa de uma chave de provedor de IA.

## Filtro por data nos arquivos

Em **Arquivos da realidade** e **Arquivos da história**, o calendário filtra pela data de envio. Os dois dias selecionados entram na busca. O período combina com os filtros de nome e mídia recebidos do Acervo e é aplicado no servidor antes da paginação.

## Critérios de fechamento

1. **Prévia navegável.** Entrar com dados fictícios, criar uma realidade, criar uma história, criar uma memória e abrir a primeira conversa. O resultado de cada ação precisa aparecer na interface.
2. **Homologação integrada.** Repetir as jornadas no Flutter apontado para a API e o SQL Server de homologação. Conferir persistência, visibilidade entre papéis e os casos sem permissão, sem vagas e com falha de rede. Para chat, usar a simulação do backend e uma conta com saldo de desenvolvimento.
3. **Aceite para uso.** Validar em Web, Android e iOS. Priorizar tamanhos pequenos, teclado, acessibilidade, convite e recuperação por e-mail. Conferir privacidade e separação entre dinheiro simulado e real antes de distribuir.

## Resultado da primeira prévia

O Flutter Web compilou com Flutter 3.50.3. No Chromium, em larguras de 1280 e 390 px, foi possível entrar, criar e abrir uma realidade, expandir as ferramentas, salvar e reencontrar uma história e uma memória, abrir uma conversa e receber uma resposta simulada. O servidor da prévia usa dados fictícios em memória. Para o aceite integrado, ainda é necessário repetir as jornadas com o backend e SQL Server de homologação.
