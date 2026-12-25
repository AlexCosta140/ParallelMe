part of 'funcionalidades_usuario.dart';

enum _Canal {
  app('No aplicativo'),
  push('Push'),
  email('E-mail');

  const _Canal(this.titulo);
  final String titulo;
  String get rota => 'api/notificacoes/preferencias/$name';
}

class CanaisUsuarioTela extends StatelessWidget {
  const CanaisUsuarioTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Canais de notificação')),
    body: ColunaCentral(
      largura: 820,
      children: [
        for (final canal in _Canal.values)
          _entrada(
            canal.titulo,
            Icons.notifications_outlined,
            () => _abrirTela<void>(context, _resumoCanal(api, canal)),
          ),
        _entrada(
          'Dispositivos de push',
          Icons.devices_outlined,
          () => _abrirTela<void>(context, _dispositivosPush(api)),
        ),
      ],
    ),
  );
}

Widget _resumoCanal(ParallelMeApi api, _Canal canal) => _ConsultaUsuario(
  api: api,
  rota: '${canal.rota}/resumo',
  titulo: 'Preferências · ${canal.titulo}',
  montar: (context, valor, _) => [
    PainelCosmos(
      child: _campos(context, objeto(valor), const {
        'tipos': 'Tipos',
        'efetivas': 'Habilitadas',
        'obrigatorias': 'Obrigatórias',
        'personalizadas': 'Personalizadas',
        'indisponiveis': 'Indisponíveis',
      }),
    ),
    _entrada(
      'Tipos de notificação',
      Icons.notifications_outlined,
      () => _abrirTela<void>(context, _tiposCanal(api, canal)),
    ),
    _entrada(
      'Categorias',
      Icons.category_outlined,
      () => _abrirTela<void>(context, _categoriasCanal(api, canal)),
    ),
    _entrada(
      'Histórico de preferências',
      Icons.history,
      () => _abrirTela<void>(context, _historicoCanal(api, canal)),
    ),
  ],
);

Widget _tiposCanal(ParallelMeApi api, _Canal canal, {String? categoria}) =>
    _ListaUsuario(
      api: api,
      rota: Uri(
        path: '${canal.rota}/tipos',
        queryParameters: {if (categoria != null) 'categoria': categoria},
      ).toString(),
      titulo: 'Tipos · ${canal.titulo}',
      montar: (context, item, atualizar) => _entrada(
        item['nome'] as String,
        Icons.notifications_outlined,
        () async {
          await _abrirTela<void>(
            context,
            _detalheCanal(api, canal, item['tipo'] as String),
          );
          if (context.mounted) atualizar();
        },
        subtitulo: item['disponivel'] != true
            ? 'Indisponível'
            : item['efetiva'] == true
            ? 'Habilitada'
            : 'Desabilitada',
      ),
    );

Widget _categoriasCanal(ParallelMeApi api, _Canal canal) => _ListaUsuario(
  api: api,
  rota: '${canal.rota}/categorias',
  titulo: 'Categorias · ${canal.titulo}',
  montar: (context, item, atualizar) => _entrada(
    item['nome'] as String,
    Icons.category_outlined,
    () async {
      await _abrirTela<void>(
        context,
        _detalheCanal(api, canal, item['codigo'] as String, categoria: true),
      );
      if (context.mounted) atualizar();
    },
    subtitulo: "${item['efetivas']} de ${item['tipos']} habilitadas",
  ),
);

Widget _detalheCanal(
  ParallelMeApi api,
  _Canal canal,
  String codigo, {
  bool categoria = false,
}) {
  final rota =
      '${canal.rota}/${categoria ? 'categorias' : 'tipos'}/${Uri.encodeComponent(codigo)}';
  return _ConsultaUsuario(
    api: api,
    rota: rota,
    titulo: '${categoria ? 'Categoria' : 'Tipo'} · ${canal.titulo}',
    montar: (context, valor, atualizar) {
      final item = objeto(valor);
      final editavel = categoria
          ? (item['tipos'] as int) > (item['obrigatorias'] as int)
          : item['disponivel'] == true && item['obrigatorio'] != true;
      return [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                item['nome'] as String,
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              _campos(context, item, const {
                'descricao': 'Descrição',
                'nomeCategoria': 'Categoria',
                'disponivel': 'Disponível',
                'obrigatorio': 'Obrigatória',
                'efetiva': 'Habilitada',
                'preferencia': 'Preferência personalizada',
                'tipos': 'Tipos',
                'efetivas': 'Habilitadas',
                'obrigatorias': 'Obrigatórias',
              }),
              if (editavel)
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    for (final habilitada in [true, false, null])
                      _BotaoUsuario(
                        habilitada == null
                            ? 'Restaurar padrão'
                            : habilitada
                            ? 'Habilitar'
                            : 'Desabilitar',
                        () async {
                          final acao = habilitada == null
                              ? 'Restaurar padrão'
                              : habilitada
                              ? 'Habilitar'
                              : 'Desabilitar';
                          final confirmou = await revisarAcao(
                            context,
                            titulo: 'Revisar preferência de notificação',
                            item: item['nome'] as String,
                            efeito: categoria
                                ? 'A preferência será aplicada aos tipos editáveis desta categoria.'
                                : 'A preferência será aplicada a este tipo de notificação.',
                            confirmar: acao,
                            icone: Icons.notifications_outlined,
                            dados: [('Ação', acao)],
                          );
                          if (!confirmou || !context.mounted) return;
                          if (habilitada == null) {
                            await api.excluir(rota);
                          } else {
                            await api.gravar('PUT', rota, {
                              'habilitada': habilitada,
                            });
                          }
                          await atualizar();
                        },
                      ),
                  ],
                ),
            ],
          ),
        ),
        if (categoria)
          _entrada(
            'Ver tipos da categoria',
            Icons.list,
            () => _abrirTela<void>(
              context,
              _tiposCanal(api, canal, categoria: codigo),
            ),
          )
        else
          _entrada(
            'Histórico deste tipo',
            Icons.history,
            () => _abrirTela<void>(
              context,
              _historicoCanal(api, canal, tipo: codigo),
            ),
          ),
      ];
    },
  );
}

Widget _historicoCanal(ParallelMeApi api, _Canal canal, {String? tipo}) =>
    _ListaUsuario(
      api: api,
      rota: Uri(
        path: '${canal.rota}/historico',
        queryParameters: {if (tipo != null) 'tipo': tipo},
      ).toString(),
      titulo: 'Histórico · ${canal.titulo}',
      montar: (context, item, _) => Card(
        child: ListTile(
          title: Text(item['tipo'] as String),
          subtitle: Text(
            [
              'Anterior: ${_preferencia(item['anterior'])}',
              'Atual: ${_preferencia(item['atual'])}',
              horarioFormatado(context, item['alteradoEm'] as String),
            ].join(' · '),
          ),
        ),
      ),
    );

String _preferencia(Object? valor) => valor == null
    ? 'Padrão'
    : valor == true
    ? 'Habilitada'
    : 'Desabilitada';
