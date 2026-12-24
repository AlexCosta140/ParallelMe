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
        for (final modo in _ModoPartilha.values) ...[
          Text(modo.titulo, style: Theme.of(context).textTheme.titleLarge),
          for (final recebidos in [false, true])
            _entrada(
              recebidos ? 'Recebidos' : 'Enviados',
              recebidos ? Icons.inbox_outlined : Icons.outbox_outlined,
              () => _abrirTela<void>(
                context,
                _resumoPartilhas(
                  api,
                  '$rotaConversas/compartilhamentos/${modo.name}',
                  modo,
                  recebidos,
                  abrirConversa,
                ),
              ),
            ),
          const SizedBox(height: 12),
        ],
      ],
    ),
  );
}

Widget _resumoPartilhas(
  ParallelMeApi api,
  String rota,
  _ModoPartilha modo,
  bool recebidos,
  ValueChanged<Dados> abrirConversa,
) {
  final secao = recebidos ? 'recebidos' : 'enviados';
  return _ConsultaUsuario(
    api: api,
    rota: '$rota/$secao/resumo',
    titulo: '${recebidos ? 'Recebidos' : 'Enviados'} · ${modo.titulo}',
    montar: (context, valor, _) => [
      PainelCosmos(
        child: _campos(context, objeto(valor), const {
          'ativos': 'Ativos',
          'revogados': 'Revogados',
          'naCaixa': 'Na caixa de entrada',
          'arquivados': 'Arquivados',
        }),
      ),
      _entrada(
        recebidos ? 'Ver recebidos' : 'Ver enviados',
        Icons.list_alt_outlined,
        () => _abrirTela<void>(
          context,
          _listarPartilhas(api, rota, modo, recebidos, abrirConversa),
        ),
      ),
    ],
  );
}

Widget _listarPartilhas(
  ParallelMeApi api,
  String rota,
  _ModoPartilha modo,
  bool recebidos,
  ValueChanged<Dados> abrirConversa, {
  String? conversa,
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
  montar: (context, item, atualizar) => PainelCosmos(
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          item['nome'] as String,
          style: Theme.of(context).textTheme.titleMedium,
        ),
        _campos(context, item, const {
          'incluidoEm': 'Incluído em',
          'removidoEm': 'Removido em',
        }),
        if (editavel && (candidatos || item['removidoEm'] == null))
          _BotaoUsuario(
            candidatos ? 'Adicionar' : 'Remover acesso',
            () async {
              final atual = await api.obter(caminho);
              final rota = "$caminho/destinatarios/${item['usuarioId']}";
              await api.gravar(
                candidatos ? 'PUT' : 'POST',
                candidatos ? rota : '$rota/remocao',
                {'versaoPublico': atual['versaoPublico']},
              );
              if (context.mounted) atualizar();
            },
            confirmar: candidatos
                ? 'A pessoa selecionada receberá acesso a esta conversa.'
                : 'O destinatário perderá acesso a este compartilhamento.',
          ),
      ],
    ),
  ),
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
