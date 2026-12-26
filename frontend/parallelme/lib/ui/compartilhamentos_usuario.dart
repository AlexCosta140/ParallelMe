part of 'funcionalidades_usuario.dart';

enum _ModoPartilha {
  continuos('Acesso contínuo'),
  copias('Cópias');

  const _ModoPartilha(this.titulo);
  final String titulo;
}

class CompartilhamentosUsuarioTela extends StatelessWidget {
  const CompartilhamentosUsuarioTela({
    super.key,
    required this.api,
    required this.rotaConversas,
    required this.abrirConversa,
  });

  final ParallelMeApi api;
  final String rotaConversas;
  final ValueChanged<Dados> abrirConversa;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Compartilhamentos de conversas')),
    body: ColunaCentral(
      largura: 820,
      children: [
        _entrada(
          'Conversas recebidas',
          Icons.inbox_outlined,
          () => _abrirTela<void>(
            context,
            _CaixaPartilhasTela(
              api: api,
              rotaConversas: rotaConversas,
              recebidos: true,
              abrirConversa: abrirConversa,
            ),
          ),
          subtitulo: 'Abra o que compartilharam com você e organize seu arquivo.',
        ),
        _entrada(
          'Conversas enviadas',
          Icons.outbox_outlined,
          () => _abrirTela<void>(
            context,
            _CaixaPartilhasTela(
              api: api,
              rotaConversas: rotaConversas,
              recebidos: false,
              abrirConversa: abrirConversa,
            ),
          ),
          subtitulo: 'Consulte seus envios e gerencie os acessos concedidos.',
        ),
      ],
    ),
  );
}

class _CaixaPartilhasTela extends StatefulWidget {
  const _CaixaPartilhasTela({
    required this.api,
    required this.rotaConversas,
    required this.recebidos,
    required this.abrirConversa,
  });

  final ParallelMeApi api;
  final String rotaConversas;
  final bool recebidos;
  final ValueChanged<Dados> abrirConversa;

  @override
  State<_CaixaPartilhasTela> createState() => _CaixaPartilhasTelaState();
}

class _CaixaPartilhasTelaState extends State<_CaixaPartilhasTela> {
  _ModoPartilha _modo = _ModoPartilha.copias;

  @override
  Widget build(BuildContext context) {
    final rota = '${widget.rotaConversas}/compartilhamentos/${_modo.name}';
    final secao = widget.recebidos ? 'recebidos' : 'enviados';
    return _listarPartilhas(
      widget.api,
      rota,
      _modo,
      widget.recebidos,
      widget.abrirConversa,
      cabecalho: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              for (final modo in _ModoPartilha.values)
                ChoiceChip(
                  label: Text(modo.titulo),
                  selected: _modo == modo,
                  onSelected: (selecionado) {
                    if (selecionado) setState(() => _modo = modo);
                  },
                ),
              TextButton.icon(
                onPressed: () => _abrirTela<void>(
                  context,
                  _ConsultaUsuario(
                    api: widget.api,
                    rota: '$rota/$secao/resumo',
                    titulo: 'Resumo · ${_modo.titulo}',
                    montar: (context, valor, _) => [
                      PainelCosmos(
                        child: _campos(context, objeto(valor), const {
                          'ativos': 'Ativos',
                          'revogados': 'Revogados',
                          'naCaixa': 'Na caixa de entrada',
                          'arquivados': 'Arquivados',
                        }),
                      ),
                    ],
                  ),
                ),
                icon: const Icon(Icons.summarize_outlined),
                label: const Text('Resumo'),
              ),
            ],
          ),
          const SizedBox(height: 8),
          Text(
            _modo == _ModoPartilha.copias
                ? 'A cópia conserva as mensagens do momento do envio.'
                : 'As novas mensagens ficam disponíveis enquanto o acesso estiver ativo.',
          ),
        ],
      ),
    );
  }
}

Widget _listarPartilhas(
  ParallelMeApi api,
  String rota,
  _ModoPartilha modo,
  bool recebidos,
  ValueChanged<Dados> abrirConversa, {
  String? conversa,
  Widget? cabecalho,
}) {
  final caminho = recebidos
      ? '$rota/recebidos'
      : conversa == null
      ? '$rota/enviados'
      : '$rota/conversas/$conversa/enviados';
  return _ListaUsuario(
    api: api,
    rota: caminho,
    titulo:
        '${conversa == null ? (recebidos ? 'Conversas recebidas' : 'Conversas enviadas') : 'Envios desta conversa'} · ${modo.titulo}',
    filtro: recebidos ? 'arquivados' : null,
    rotuloFiltro: recebidos ? 'Mostrar arquivados' : null,
    cabecalho: cabecalho,
    montar: (context, item, atualizar) => _entrada(
      item['titulo'] as String? ?? 'Conversa compartilhada',
      Icons.forum_outlined,
      () async {
        await _abrirTela<void>(
          context,
          _detalhePartilha(
            api,
            rota,
            modo,
            recebidos,
            item['compartilhamentoId'] as String,
            abrirConversa,
          ),
        );
        if (context.mounted) atualizar();
      },
      subtitulo: horarioFormatado(context, item['compartilhadoEm'] as String),
    ),
  );
}

Widget _detalhePartilha(
  ParallelMeApi api,
  String rota,
  _ModoPartilha modo,
  bool recebidos,
  String id,
  ValueChanged<Dados> abrirConversa,
) {
  final caminho = '$rota/${recebidos ? 'recebidos' : 'enviados'}/$id';
  return _ConsultaUsuario(
    api: api,
    rota: caminho,
    titulo:
        '${recebidos ? 'Conversa recebida' : 'Conversa enviada'} · ${modo.titulo}',
    montar: (context, valor, atualizar) {
      final item = objeto(valor);
      final arquivada = item['arquivadoEm'] != null;
      return [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                item['titulo'] as String? ?? 'Conversa compartilhada',
                style: Theme.of(context).textTheme.titleLarge,
              ),
              _campos(context, item, const {
                'compartilhadoEm': 'Compartilhada em',
                'revogadoEm': 'Revogada em',
                'arquivadoEm': 'Arquivada em',
              }),
              if (!recebidos)
                Text(
                  item['escopo'] == 1
                      ? 'Compartilhada com participantes da realidade'
                      : 'Compartilhada com pessoas selecionadas',
                ),
            ],
          ),
        ),
        if (recebidos) ...[
          _entrada(
            'Abrir conversa',
            Icons.forum_outlined,
            () => abrirConversa(item),
          ),
          _BotaoUsuario(
            arquivada ? 'Desarquivar conversa' : 'Arquivar conversa',
            () async {
              final acao = arquivada
                  ? 'Desarquivar conversa recebida'
                  : 'Arquivar conversa recebida';
              final confirmou = await revisarAcao(
                context,
                titulo: acao,
                item: item['titulo'] as String? ?? 'Conversa compartilhada',
                efeito: arquivada
                    ? 'A conversa voltará para sua lista de recebidas.'
                    : 'A conversa será movida para seus recebidos arquivados.',
                confirmar: acao,
                icone: arquivada ? Icons.unarchive_outlined : Icons.archive_outlined,
                dados: [('Formato', modo.titulo)],
              );
              if (!confirmou || !context.mounted) return;
              if (arquivada) {
                await api.excluir('$caminho/arquivo');
              } else {
                await api.gravar('PUT', '$caminho/arquivo', {});
              }
              await atualizar();
            },
          ),
        ] else ...[
          if (item['status'] == 1)
            _BotaoUsuario('Revogar compartilhamento', () async {
              final confirmou = await revisarAcao(
                context,
                titulo: 'Revogar compartilhamento',
                item: item['titulo'] as String? ?? 'Conversa compartilhada',
                efeito: 'Os destinatários perderão acesso a este envio no ParallelMe.',
                confirmar: 'Revogar acesso',
                icone: Icons.link_off_rounded,
                dados: [
                  ('Formato', modo.titulo),
                  ('Público', _escopo(item['escopo'])),
                ],
              );
              if (!confirmou || !context.mounted) return;
              final rotaEnvio = Uri(
                pathSegments: [
                  ...Uri.parse(rota).pathSegments.take(4),
                  item['conversaId'] as String,
                  'compartilhamentos',
                  id,
                ],
              ).toString();
              await api.excluir(rotaEnvio);
              if (context.mounted) await atualizar();
            }),
          if (item['status'] == 1)
            _entrada(
              'Editar público do envio',
              Icons.manage_accounts_outlined,
              () async {
                final alterou = await _abrirTela<bool>(
                  context,
                  _EditarPublicoConversaTela(api: api, rota: caminho, envio: item),
                );
                if (alterou == true && context.mounted) await atualizar();
              },
            ),
          _entrada(
            'Envios desta conversa',
            Icons.outbox_outlined,
            () => _abrirTela<void>(
              context,
              _listarPartilhas(
                api,
                rota,
                modo,
                false,
                abrirConversa,
                conversa: item['conversaId'] as String,
              ),
            ),
          ),
          _entrada(
            'Destinatários',
            Icons.people_outline,
            () => _abrirTela<void>(
              context,
              _publicoPartilha(
                api,
                caminho,
                candidatos: false,
                editavel: item['status'] == 1 && item['escopo'] == 2,
              ),
            ),
          ),
          if (item['status'] == 1)
            _entrada(
              'Pessoas disponíveis',
              Icons.person_add_alt,
              () => _abrirTela<void>(
                context,
                _publicoPartilha(
                  api,
                  caminho,
                  candidatos: true,
                  editavel: item['escopo'] == 2,
                ),
              ),
            ),
          _entrada(
            'Histórico do público',
            Icons.history,
            () => _abrirTela<void>(context, _historicoPartilha(api, caminho)),
          ),
        ],
      ];
    },
  );
}

Widget _publicoPartilha(
  ParallelMeApi api,
  String caminho, {
  required bool candidatos,
  required bool editavel,
}) => _ListaUsuario(
  api: api,
  rota: '$caminho/${candidatos ? 'candidatos' : 'destinatarios'}',
  titulo: candidatos
      ? 'Pessoas disponíveis para compartilhar'
      : 'Destinatários do compartilhamento',
  filtro: candidatos ? null : 'incluirRemovidos',
  rotuloFiltro: candidatos ? null : 'Incluir destinatários removidos',
  montar: (context, item, atualizar) => _entrada(
    item['nome'] as String,
    candidatos ? Icons.person_add_alt : Icons.person_outline,
    () async {
      await _abrirTela<void>(
        context,
        _detalhePessoaPartilha(api, caminho, item, candidatos, editavel),
      );
      if (context.mounted) atualizar();
    },
    subtitulo: candidatos
        ? 'Participante elegível'
        : item['removidoEm'] == null
        ? 'Incluído na seleção'
        : 'Removido da seleção',
  ),
);

Widget _detalhePessoaPartilha(
  ParallelMeApi api,
  String caminho,
  Dados pessoa,
  bool candidata,
  bool editavel,
) => _ConsultaUsuario(
  api: api,
  rota: caminho,
  titulo: 'Acesso da pessoa',
  montar: (context, valor, _) {
    final envio = objeto(valor);
    final nome = pessoa['nome'] as String;
    final conversa = envio['titulo'] as String? ?? 'Conversa compartilhada';
    final removido = pessoa['removidoEm'] != null;
    final ativo = envio['status'] == 1;
    final individual = envio['escopo'] == 2;
    final acao = candidata ? 'Adicionar acesso' : 'Remover acesso';
    final icone = candidata
        ? Icons.person_add_alt
        : Icons.person_remove_outlined;
    return [
      PainelCosmos(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Icon(Icons.person_outline, size: 34, color: ciano),
            const SizedBox(height: 12),
            Text(nome, style: Theme.of(context).textTheme.headlineSmall),
            const SizedBox(height: 8),
            Text(conversa),
            Text('Público · ${_escopo(envio['escopo'])}'),
            _campos(context, pessoa, const {
              'incluidoEm': 'Incluído em',
              'removidoEm': 'Removido em',
            }),
          ],
        ),
      ),
      if (!ativo || !individual)
        Aviso(
          !ativo
              ? 'Este compartilhamento foi revogado.'
              : 'Este envio acompanha o acesso dos participantes da realidade.',
        ),
      if (editavel && ativo && individual && !removido)
        _BotaoUsuario(acao, () async {
          final confirmou = await revisarAcao(
            context,
            titulo: candidata
                ? 'Revisar inclusão de acesso'
                : 'Revisar remoção de acesso',
            item: nome,
            efeito: candidata
                ? 'A pessoa receberá acesso a este envio da conversa.'
                : 'A pessoa perderá acesso a este envio da conversa.',
            confirmar: acao,
            icone: icone,
            dados: [('Conversa', conversa)],
          );
          if (!confirmou || !context.mounted) return;
          final rota = "$caminho/destinatarios/${pessoa['usuarioId']}";
          try {
            await api.gravar(
              candidata ? 'PUT' : 'POST',
              candidata ? rota : '$rota/remocao',
              {'versaoPublico': envio['versaoPublico']},
            );
          } on ApiFalha catch (erro) {
            if (erro.status != 409) rethrow;
            if (!context.mounted) return;
            ScaffoldMessenger.of(context).showSnackBar(
              const SnackBar(
                content: Text(
                  'A alteração não foi aplicada. Confira se o envio continua ativo e mantenha ao menos um destinatário na seleção.',
                ),
              ),
            );
            Navigator.of(context).pop();
            return;
          }
          if (context.mounted) Navigator.of(context).pop();
        }),
    ];
  },
);

Widget _historicoPartilha(ParallelMeApi api, String caminho) => _ListaUsuario(
  api: api,
  rota: '$caminho/historico',
  titulo: 'Histórico do público',
  montar: (context, item, _) => PainelCosmos(
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(horarioFormatado(context, item['registradoEm'] as String)),
        Text('Público anterior · ${_escopo(item['escopoAnterior'])}'),
        Text('Novo público · ${_escopo(item['escopoNovo'])}'),
        Text("Incluídos · ${(item['incluidos'] as List).length}"),
        Text("Removidos · ${(item['removidos'] as List).length}"),
      ],
    ),
  ),
);

String _escopo(Object? codigo) =>
    codigo == 1 ? 'Participantes da realidade' : 'Pessoas selecionadas';
