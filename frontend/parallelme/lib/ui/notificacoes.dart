import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'armazenamento.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'missoes.dart';
import 'funcionalidades_usuario.dart';

const _rota = 'api/notificacoes';

enum _Filtro {
  caixa('Caixa de entrada', 'Você ainda não tem notificações.'),
  novas('Não lidas', 'Você está em dia com as notificações.'),
  arquivo('Arquivadas', 'Nenhuma notificação arquivada.');

  const _Filtro(this.titulo, this.vazia);
  final String titulo;
  final String vazia;
}

class NotificacoesPainel extends StatefulWidget {
  const NotificacoesPainel({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<NotificacoesPainel> createState() => _NotificacoesPainelState();
}

class _NotificacoesPainelState extends State<NotificacoesPainel> {
  _Filtro _filtro = _Filtro.caixa;
  Dados? _categoria;
  bool _prioritarias = false;
  bool _agrupar = true;
  int _versao = 0;
  bool _ocupado = false;
  late Future<Dados> _total = _contar();
  late Future<List<Dados>> _categorias = _listarCategorias();

  Map<String, String> get _filtros => {
    'somenteNaoLidas': '${_filtro == _Filtro.novas}',
    'arquivadas': '${_filtro == _Filtro.arquivo}',
    'prioritarias': '$_prioritarias',
  };

  Future<Dados> _contar() => widget.api.obter('$_rota/nao-lidas/total');

  Future<List<Dados>> _listarCategorias() => widget.api.listar(
    Uri(path: '$_rota/categorias', queryParameters: _filtros).toString(),
  );

  void _alterarFiltro(_Filtro filtro, bool prioritarias) {
    if (_filtro == filtro && _prioritarias == prioritarias) return;
    setState(() {
      _filtro = filtro;
      _prioritarias = prioritarias;
      _categoria = null;
      _categorias = _listarCategorias();
    });
  }

  void _atualizar() => setState(() {
    _versao++;
    _total = _contar();
    _categorias = _listarCategorias();
  });

  Future<void> _abrirPreferencias() async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(builder: (_) => CanaisUsuarioTela(api: widget.api)),
    );
    if (mounted) _atualizar();
  }

  Future<void> _marcarTodas() async {
    if (_ocupado) return;
    final ate = DateTime.now().toUtc().toIso8601String();
    final categoria = _categoria;
    final prioritarias = _prioritarias;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar leitura em lote',
      item: [
        prioritarias
            ? 'Alertas prioritários'
            : 'Notificações da caixa de entrada',
        if (categoria != null) categoria['nome'] as String,
      ].join(' · '),
      efeito: 'Essas notificações sairão da lista de não lidas e continuarão disponíveis na caixa de entrada.',
      confirmar: 'Marcar como lidas',
      icone: Icons.done_all_rounded,
      dados: [('Até', horarioFormatado(context, ate))],
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() => _ocupado = true);
    try {
      await widget.api.gravar(
        'PUT',
        Uri(
          path: '$_rota/lidas',
          queryParameters: {
            'ate': ate,
            if (categoria != null) 'categoria': categoria['codigo'] as String,
            if (prioritarias) 'prioritarias': 'true',
          },
        ).toString(),
        {},
      );
      if (mounted) _atualizar();
    } catch (erro) {
      if (mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(erroVisivel(erro))));
      }
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _abrir(String id) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _Detalhe(api: widget.api, id: id),
      ),
    );
    if (mounted) _atualizar();
  }

  Widget _seletorCategoria() => FutureBuilder<List<Dados>>(
    future: _categorias,
    builder: (context, estado) {
      if (estado.connectionState != ConnectionState.done) {
        return const SizedBox.shrink();
      }
      if (estado.hasError) {
        return const Text('Categorias indisponíveis nesta consulta.');
      }
      final categorias = <String, Dados>{
        if (_categoria case final Dados selecionada)
          selecionada['codigo'] as String: selecionada,
        for (final item in estado.data ?? const <Dados>[])
          item['codigo'] as String: item,
      };
      if (categorias.isEmpty) return const SizedBox.shrink();
      final selecionada = _categoria?['codigo'] as String?;
      return Padding(
        padding: const EdgeInsets.only(top: 8),
        child: SizedBox(
          width: 360,
          child: DropdownButtonFormField<String>(
            key: ValueKey(selecionada),
            initialValue: selecionada ?? '',
            isExpanded: true,
            decoration: const InputDecoration(labelText: 'Categoria'),
            items: [
              const DropdownMenuItem(
                value: '',
                child: Text('Todas as categorias'),
              ),
              for (final item in categorias.values)
                DropdownMenuItem(
                  value: item['codigo'] as String,
                  child: Text(
                    item['nome'] as String,
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
            ],
            onChanged: (codigo) =>
                setState(() => _categoria = categorias[codigo]),
          ),
        ),
      );
    },
  );

  @override
  Widget build(BuildContext context) => ListaPaginada(
    api: widget.api,
    rota: Uri(
      path: _rota,
      queryParameters: {
        ..._filtros,
        'agruparPorCategoria': '$_agrupar',
        if (_categoria case final Dados categoria)
          'categoria': categoria['codigo'] as String,
      },
    ).toString(),
    versao: _versao,
    vazia: _prioritarias || _categoria != null
        ? 'Nenhuma notificação corresponde aos filtros.'
        : _filtro.vazia,
    cabecalho: [
      PainelCosmos(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Notificações',
              style: Theme.of(context).textTheme.headlineMedium,
            ),
            FutureBuilder<Dados>(
              future: _total,
              builder: (context, estado) {
                final total = estado.data?['total'];
                return estado.connectionState == ConnectionState.done &&
                        total is int
                    ? Text(total == 1 ? '1 não lida' : '$total não lidas')
                    : const SizedBox.shrink();
              },
            ),
            const SizedBox(height: 16),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (final filtro in _Filtro.values)
                  ChoiceChip(
                    label: Text(filtro.titulo),
                    selected: _filtro == filtro,
                    onSelected: (_) => _alterarFiltro(filtro, _prioritarias),
                  ),
              ],
            ),
            const SizedBox(height: 8),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                FilterChip(
                  label: const Text('Só prioritárias'),
                  selected: _prioritarias,
                  onSelected: (valor) => _alterarFiltro(_filtro, valor),
                ),
                FilterChip(
                  label: const Text('Agrupar por categoria'),
                  selected: _agrupar,
                  onSelected: (valor) => setState(() => _agrupar = valor),
                ),
              ],
            ),
            _seletorCategoria(),
            const SizedBox(height: 8),
            Wrap(
              spacing: 8,
              children: [
                if (_filtro != _Filtro.arquivo)
                  TextButton.icon(
                    onPressed: _ocupado ? null : _marcarTodas,
                    icon: const Icon(Icons.done_all_rounded),
                    label: const Text('Marcar todas como lidas'),
                  ),
                TextButton.icon(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _AlertasEmail(api: widget.api),
                    ),
                  ),
                  icon: const Icon(Icons.mail_outline_rounded),
                  label: const Text('Alertas por e-mail'),
                ),
                TextButton.icon(
                  icon: const Icon(Icons.tune_rounded),
                  label: const Text('Preferências de notificação'),
                  onPressed: _abrirPreferencias,
                ),
                IconButton(
                  tooltip: 'Atualizar notificações',
                  onPressed: _atualizar,
                  icon: const Icon(Icons.refresh_rounded),
                ),
              ],
            ),
          ],
        ),
      ),
      const SizedBox(height: 16),
    ],
    montar: (itens) => Column(
      children: [
        for (var i = 0; i < itens.length; i++) ...[
          if (_agrupar &&
              (i == 0 || itens[i]['categoria'] != itens[i - 1]['categoria']))
            Padding(
              padding: const EdgeInsets.fromLTRB(4, 12, 4, 6),
              child: Align(
                alignment: Alignment.centerLeft,
                child: Semantics(
                  header: true,
                  child: Text(
                    itens[i]['nomeCategoria'] as String? ??
                        'Outras notificações',
                    style: Theme.of(context).textTheme.titleMedium,
                  ),
                ),
              ),
            ),
          _NotificacaoCartao(
            item: itens[i],
            abrir: () => _abrir(itens[i]['notificacaoId'] as String),
          ),
        ],
      ],
    ),
  );
}

class _NotificacaoCartao extends StatelessWidget {
  const _NotificacaoCartao({required this.item, required this.abrir});

  final Dados item;
  final VoidCallback abrir;

  @override
  Widget build(BuildContext context) {
    final lida = item['lida'] == true;
    final prioridade = switch (item['prioridade']) {
      'CRITICA' => 'Crítica',
      'ALTA' => 'Alta prioridade',
      _ => null,
    };
    return Card(
      child: ListTile(
        leading: Icon(
          lida
              ? Icons.notifications_none_rounded
              : Icons.notifications_active_outlined,
          color: switch (item['prioridade']) {
            'CRITICA' => Theme.of(context).colorScheme.error,
            'ALTA' => ambarMissao,
            _ => ciano,
          },
          semanticLabel: lida ? 'Lida' : 'Não lida',
        ),
        title: Text(item['titulo'] as String),
        subtitle: Text(
          [
            if (prioridade != null) prioridade,
            item['mensagem'] as String,
          ].join(' · '),
          maxLines: 2,
          overflow: TextOverflow.ellipsis,
        ),
        trailing: const Icon(Icons.chevron_right_rounded),
        onTap: abrir,
      ),
    );
  }
}

class _Detalhe extends StatefulWidget {
  const _Detalhe({required this.api, required this.id});
  final ParallelMeApi api;
  final String id;

  @override
  State<_Detalhe> createState() => _DetalheState();
}

class _DetalheState extends State<_Detalhe> {
  String get _caminho => '$_rota/${widget.id}';
  late Future<Dados> _dados = _carregar(marcarLida: true);
  bool _ocupado = false;
  String? _erro;

  Future<Dados> _carregar({bool marcarLida = false}) async {
    final item = await widget.api.obter(_caminho);
    if (!marcarLida || item['lida'] == true) return item;
    try {
      await widget.api.gravar('PUT', '$_caminho/lida', {});
      return {...item, 'lida': true};
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
      return item;
    }
  }

  Future<void> _alterar(
    String recurso,
    bool ativar, {
    String titulo = 'Notificação selecionada',
  }) async {
    if (_ocupado) return;
    if (recurso == 'arquivo') {
      final acao = ativar ? 'Arquivar notificação' : 'Desarquivar notificação';
      final confirmou = await revisarAcao(
        context,
        titulo: acao,
        item: titulo,
        efeito: ativar
            ? 'A notificação ficará na lista de arquivadas.'
            : 'A notificação voltará para a caixa de entrada.',
        confirmar: acao,
        icone: ativar ? Icons.archive_outlined : Icons.unarchive_outlined,
      );
      if (!confirmou || !mounted || _ocupado) return;
    }
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final rota = '$_caminho/$recurso';
      if (ativar) {
        await widget.api.gravar('PUT', rota, {});
      } else {
        await widget.api.excluir(rota);
      }
      if (mounted) setState(() => _dados = _carregar());
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Notificação')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (item) {
        final lida = item['lida'] == true;
        final arquivada = item['arquivada'] == true;
        return ColunaCentral(
          largura: 800,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    item['titulo'] as String,
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  const SizedBox(height: 12),
                  SelectableText(item['mensagem'] as String),
                  const SizedBox(height: 18),
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      if (item['entidadeTipo'] == 'ARMAZENAMENTO')
                        FilledButton.tonalIcon(
                          onPressed: _ocupado
                              ? null
                              : () => Navigator.of(context).push<void>(
                                  MaterialPageRoute(
                                    builder: (_) =>
                                        ArmazenamentoTela(api: widget.api),
                                  ),
                                ),
                          icon: const Icon(Icons.storage_outlined),
                          label: const Text('Ver consumo de armazenamento'),
                        ),
                      if (item['tipo'] == 'LEMBRETE_MISSAO')
                        TextButton.icon(
                          onPressed: _ocupado
                              ? null
                              : () {
                                  final id = item['entidadeId'];
                                  if (item['entidadeTipo'] == 'MISSAO' &&
                                      id is String &&
                                      id.isNotEmpty) {
                                    abrirMissao(context, widget.api, id);
                                  } else {
                                    Navigator.of(context).push<void>(
                                      MaterialPageRoute(
                                        builder: (_) => Scaffold(
                                          appBar: AppBar(
                                            title: const Text('Missões'),
                                          ),
                                          body: MissoesPainel(api: widget.api),
                                        ),
                                      ),
                                    );
                                  }
                                },
                          icon: const Icon(Icons.flag_outlined),
                          label: Text(
                            item['entidadeTipo'] == 'MISSAO' &&
                                    item['entidadeId'] is String
                                ? 'Abrir missão'
                                : 'Ver minhas missões',
                          ),
                        ),
                      OutlinedButton.icon(
                        onPressed: _ocupado
                            ? null
                            : () => _alterar('lida', !lida),
                        icon: Icon(
                          lida ? Icons.markunread_outlined : Icons.done_rounded,
                        ),
                        label: Text(
                          lida ? 'Marcar como não lida' : 'Marcar como lida',
                        ),
                      ),
                      OutlinedButton.icon(
                        onPressed: _ocupado
                            ? null
                            : () => _alterar(
                                'arquivo',
                                !arquivada,
                                titulo: item['titulo'] as String,
                              ),
                        icon: Icon(
                          arquivada
                              ? Icons.unarchive_outlined
                              : Icons.archive_outlined,
                        ),
                        label: Text(arquivada ? 'Desarquivar' : 'Arquivar'),
                      ),
                    ],
                  ),
                ],
              ),
            ),
            if (_erro != null) Aviso(_erro!, erro: true),
          ],
        );
      },
    ),
  );
}

class _AlertasEmail extends StatefulWidget {
  const _AlertasEmail({required this.api});
  final ParallelMeApi api;

  @override
  State<_AlertasEmail> createState() => _AlertasEmailState();
}

class _AlertasEmailState extends State<_AlertasEmail> {
  static const _caminho = '$_rota/preferencias/alertas-cota/email';
  late Future<List<Dados>> _dados = _consultar();
  bool _ocupado = false;
  String? _erro;

  Future<List<Dados>> _consultar() async =>
      lista(await widget.api.consultar(_caminho));

  Future<void> _alterar(bool inscrever) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final retorno = inscrever
          ? await widget.api.gravar('PUT', _caminho, {})
          : await widget.api.excluir(_caminho);
      final preferencias = lista(retorno);
      if (mounted) setState(() => _dados = Future.value(preferencias));
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Alertas por e-mail')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _consultar()),
      montar: (dados) {
        final inscrito = dados.any(
          (preferencia) => preferencia['inscrito'] == true,
        );
        final habilitado = dados.any(
          (preferencia) => preferencia['habilitadoNoSistema'] == true,
        );
        return ColunaCentral(
          largura: 760,
          children: [
            PainelCosmos(
              child: SwitchListTile(
                secondary: const Icon(Icons.mail_outline_rounded, color: ciano),
                title: const Text('Alertas de cota de armazenamento'),
                subtitle: Text(
                  habilitado
                      ? 'Receba por e-mail os avisos sobre a cota de armazenamento.'
                      : 'O envio desses alertas está desativado no momento.',
                ),
                value: inscrito,
                onChanged: _ocupado || (!habilitado && !inscrito)
                    ? null
                    : _alterar,
              ),
            ),
            if (_erro != null) Aviso(_erro!, erro: true),
          ],
        );
      },
    ),
  );
}

// class _AlertasEmailState extends State<_AlertasEmail> {
//   static const _caminho = '$_rota/preferencias/alertas-cota/email';
//   late Future<Dados> _dados = widget.api.obter(_caminho);
//   bool _ocupado = false;
//   String? _erro;
//
//   Future<void> _alterar(bool inscrever) async {
//     if (_ocupado) return;
//     final confirmou = await revisarAcao(
//       context,
//       titulo: 'Revisar alertas de armazenamento',
//       item: 'Alertas por e-mail',
//       efeito: inscrever
//           ? 'Você poderá receber avisos sobre sua cota por e-mail.'
//           : 'Você deixará de receber por e-mail os avisos sobre sua cota.',
//       confirmar: inscrever ? 'Ativar alertas' : 'Desativar alertas',
//       icone: Icons.mail_outline_rounded,
//     );
//     if (!confirmou || !mounted || _ocupado) return;
//     setState(() {
//       _ocupado = true;
//       _erro = null;
//     });
//     try {
//       final retorno = inscrever
//           ? await widget.api.gravar('PUT', _caminho, {})
//           : await widget.api.excluir(_caminho);
//       if (mounted) setState(() => _dados = Future.value(objeto(retorno)));
//     } catch (erro) {
//       if (mounted) setState(() => _erro = erroVisivel(erro));
//     } finally {
//       if (mounted) setState(() => _ocupado = false);
//     }
//   }
//
//   @override
//   Widget build(BuildContext context) => Scaffold(
//     appBar: AppBar(title: const Text('Alertas por e-mail')),
//     body: Leitura(
//       futuro: _dados,
//       recarregar: () => setState(() => _dados = widget.api.obter(_caminho)),
//       montar: (dados) {
//         final inscrito = dados['inscrito'] == true;
//         final habilitado = dados['habilitadoNoSistema'] == true;
//         return ColunaCentral(
//           largura: 760,
//           children: [
//             PainelCosmos(
//               child: SwitchListTile(
//                 secondary: const Icon(Icons.mail_outline_rounded, color: ciano),
//                 title: const Text('Alertas de cota de armazenamento'),
//                 subtitle: Text(
//                   habilitado
//                       ? 'Receba por e-mail os avisos sobre a cota de armazenamento.'
//                       : 'O envio desses alertas está desativado no momento.',
//                 ),
//                 value: inscrito,
//                 onChanged: _ocupado || (!habilitado && !inscrito)
//                     ? null
//                     : _alterar,
//               ),
//             ),
//             if (_erro != null) Aviso(_erro!, erro: true),
//           ],
//         );
//       },
//     ),
//   );
// }
