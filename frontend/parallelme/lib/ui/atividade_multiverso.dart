part of 'multiverso.dart';

typedef _AtividadeRealidade = ({Dados vida, Map<String, int>? dias});

int _totalAtividade(_AtividadeRealidade atividade) =>
    atividade.dias?.values.fold<int>(0, (total, dia) => total + dia) ?? 0;

class _AtividadeMultiversoTela extends StatefulWidget {
  const _AtividadeMultiversoTela({
    required this.api,
    required this.usuarioId,
    required this.vidas,
    required this.abrir,
    required this.diaria,
  });

  final ParallelMeApi api;
  final String usuarioId;
  final List<Dados> vidas;
  final Future<void> Function(Dados) abrir;
  final bool diaria;

  @override
  State<_AtividadeMultiversoTela> createState() =>
      _AtividadeMultiversoTelaState();
}

class _AtividadeMultiversoTelaState extends State<_AtividadeMultiversoTela> {
  late Future<List<_AtividadeRealidade>> _dados;
  late DateTime _hoje;
  int _semanasAtras = 0;
  bool _iniciado = false;

  DateTime get _segunda => _hoje.subtract(Duration(days: _hoje.weekday - 1));
  DateTime get _inicio => widget.diaria
      ? _hoje
      : _segunda.subtract(Duration(days: _semanasAtras * 7));
  DateTime get _fim => widget.diaria || _semanasAtras == 0
      ? _hoje
      : _inicio.add(const Duration(days: 6));

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (!_iniciado) {
      _iniciado = true;
      _buscar();
    }
  }

  void _buscar() {
    final agora = noFusoPreferido(context, DateTime.now());
    _hoje = DateTime.utc(agora.year, agora.month, agora.day);
    _dados = _carregarAtividade(widget.api, widget.vidas, _inicio, _fim);
  }

  void _recarregar() => setState(_buscar);

  @override
  Widget build(BuildContext context) {
    final titulo = widget.diaria ? 'Pulso do Dia' : 'Resumo do Multiverso';
    return Scaffold(
      appBar: AppBar(
        title: Text(titulo),
        actions: [
          IconButton(
            tooltip: 'Atualizar atividade',
            onPressed: _recarregar,
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: Leitura(
        futuro: _dados,
        recarregar: _recarregar,
        montar: (atividades) {
          final ordenadas = atividades.toList()
            ..sort((a, b) {
              if ((a.dias == null) != (b.dias == null)) {
                return a.dias == null ? 1 : -1;
              }
              final porTotal = _totalAtividade(b).compareTo(_totalAtividade(a));
              if (porTotal != 0) return porTotal;
              return (a.vida['nome'] as String).compareTo(b.vida['nome'] as String);
            });
          final disponiveis = atividades.where((item) => item.dias != null);
          final total = disponiveis.fold<int>(
            0,
            (soma, item) => soma + _totalAtividade(item),
          );
          final parcial = disponiveis.length != atividades.length;
          return ColunaCentral(
            largura: 800,
            children: [
              PainelCosmos(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Icon(
                      widget.diaria
                          ? Icons.bolt_outlined
                          : Icons.insights_outlined,
                      color: ciano,
                      size: 34,
                    ),
                    const SizedBox(height: 12),
                    Text(
                      _rotuloPeriodo(context, _inicio, _fim),
                      style: Theme.of(context).textTheme.headlineSmall,
                    ),
                    const SizedBox(height: 8),
                    Text(
                      disponiveis.isEmpty && atividades.isNotEmpty
                          ? 'A atividade está indisponível.'
                          : '$total ${total == 1 ? 'item na linha do tempo' : 'itens na linha do tempo'}',
                    ),
                    const Text(
                      'Histórias, memórias visíveis e marcos pessoais.',
                    ),
                    if (!widget.diaria) ...[
                      const SizedBox(height: 12),
                      Wrap(
                        spacing: 10,
                        children: [
                          OutlinedButton(
                            onPressed: () => setState(() {
                              _semanasAtras++;
                              _buscar();
                            }),
                            child: const Text('Semana anterior'),
                          ),
                          TextButton(
                            onPressed: _semanasAtras == 0
                                ? null
                                : () => setState(() {
                                    _semanasAtras--;
                                    _buscar();
                                  }),
                            child: const Text('Semana seguinte'),
                          ),
                        ],
                      ),
                    ],
                  ],
                ),
              ),
              const SizedBox(height: 16),
              if (parcial)
                const Aviso(
                  'Algumas realidades estão indisponíveis. O total considera as consultas concluídas.',
                ),
              if (atividades.isEmpty)
                const Aviso(
                  'Crie uma realidade para acompanhar sua atividade.',
                ),
              if (atividades.isNotEmpty && total == 0 && !parcial)
                const Aviso(
                  'Nenhum item consta na linha do tempo para este período.',
                ),
              if (!widget.diaria) ...[
                Wrap(
                  spacing: 10,
                  runSpacing: 8,
                  children: [
                    OutlinedButton.icon(
                      onPressed: () {
                        final inicio = _inicio;
                        final fim = _fim;
                        Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => _MissoesDoPeriodoTela(
                              api: widget.api,
                              inicio: inicio,
                              fim: fim,
                            ),
                          ),
                        );
                      },
                      icon: const Icon(Icons.flag_outlined),
                      label: const Text('Missões concluídas'),
                    ),
                    if (atividades.isNotEmpty)
                      OutlinedButton.icon(
                        onPressed: () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => _CompararSemanasTela(
                              api: widget.api,
                              vidas: widget.vidas,
                              hoje: _hoje,
                            ),
                          ),
                        ),
                        icon: const Icon(Icons.compare_arrows_rounded),
                        label: const Text('Comparar semanas completas'),
                      ),
                  ],
                ),
                const SizedBox(height: 12),
              ],
              for (final atividade in ordenadas)
                Card(
                  child: ListTile(
                    leading: Icon(
                      iconeVida(atividade.vida['icone']),
                      color: ciano,
                    ),
                    title: Text(atividade.vida['nome'] as String),
                    subtitle: Text(
                      atividade.dias == null
                          ? 'Consulta indisponível'
                          : '${_totalAtividade(atividade)} itens',
                    ),
                    trailing: const Icon(Icons.chevron_right_rounded),
                    onTap: atividade.dias == null
                        ? () => widget.abrir(atividade.vida)
                        : () async {
                            final inicio = _inicio;
                            final fim = _fim;
                            await Navigator.of(context).push<void>(
                              MaterialPageRoute(
                                builder: (_) => widget.diaria
                                    ? _DiaDaRealidadeTela(
                                        api: widget.api,
                                        usuarioId: widget.usuarioId,
                                        vida: atividade.vida,
                                        dia: inicio,
                                        abrir: widget.abrir,
                                      )
                                    : _SemanaDaRealidadeTela(
                                        api: widget.api,
                                        usuarioId: widget.usuarioId,
                                        atividade: atividade,
                                        inicio: inicio,
                                        fim: fim,
                                        abrir: widget.abrir,
                                      ),
                              ),
                            );
                            if (mounted) _recarregar();
                          },
                  ),
                ),
            ],
          );
        },
      ),
    );
  }
}

Future<List<_AtividadeRealidade>> _carregarAtividade(
  ParallelMeApi api,
  List<Dados> vidas,
  DateTime inicio,
  DateTime fim,
) async {
  final atividade = <_AtividadeRealidade>[];
  const simultaneas = 4;
  for (var posicao = 0; posicao < vidas.length; posicao += simultaneas) {
    atividade.addAll(
      await Future.wait(
        vidas.skip(posicao).take(simultaneas).map((vida) async {
          try {
            final itens = await api.listar(
              _rotaAtividade(vida, inicio, fim, '/dias'),
            );
            return (
              vida: vida,
              dias: {
                for (final item in itens)
                  item['dia'] as String: item['total'] as int,
              },
            );
          } on Exception {
            return (vida: vida, dias: null);
          }
        }),
      ),
    );
  }
  return atividade;
}

String _rotaAtividade(
  Dados vida,
  DateTime inicio,
  DateTime fim, [
  String sufixo = '',
]) => Uri(
  path: "api/vidas/${vida['vidaId']}/linha-tempo$sufixo",
  queryParameters: {'de': diaIso(inicio), 'ate': diaIso(fim)},
).toString();

String _rotuloPeriodo(BuildContext context, DateTime inicio, DateTime fim) =>
    inicio == fim
    ? dataPreferida(context, inicio)
    : '${dataPreferida(context, inicio)} a ${dataPreferida(context, fim)}';

class _SemanaDaRealidadeTela extends StatelessWidget {
  const _SemanaDaRealidadeTela({
    required this.api,
    required this.usuarioId,
    required this.atividade,
    required this.inicio,
    required this.fim,
    required this.abrir,
  });

  final ParallelMeApi api;
  final String usuarioId;
  final _AtividadeRealidade atividade;
  final DateTime inicio;
  final DateTime fim;
  final Future<void> Function(Dados) abrir;

  @override
  Widget build(BuildContext context) {
    final dias = atividade.dias!;
    final vida = atividade.vida;
    final total = dias.values.fold<int>(0, (a, b) => a + b);
    return Scaffold(
      appBar: AppBar(title: const Text('Semana da realidade')),
      body: ColunaCentral(
        largura: 760,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  vida['nome'] as String,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 8),
                Text(_rotuloPeriodo(context, inicio, fim)),
                Text(
                  '$total itens em ${dias.values.where((total) => total > 0).length} dias com atividade',
                ),
              ],
            ),
          ),
          const SizedBox(height: 12),
          for (
            var dia = inicio;
            !dia.isAfter(fim);
            dia = dia.add(const Duration(days: 1))
          )
            Card(
              child: ListTile(
                leading: const Icon(Icons.calendar_today_outlined),
                title: Text(dataPreferida(context, dia)),
                subtitle: Text('${dias[diaIso(dia)] ?? 0} itens'),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => Navigator.of(context).push<void>(
                  MaterialPageRoute(
                    builder: (_) => _DiaDaRealidadeTela(
                      api: api,
                      usuarioId: usuarioId,
                      vida: vida,
                      dia: dia,
                      abrir: abrir,
                    ),
                  ),
                ),
              ),
            ),
          const SizedBox(height: 12),
          OutlinedButton.icon(
            onPressed: () => abrir(vida),
            icon: const Icon(Icons.open_in_new_rounded),
            label: const Text('Abrir realidade'),
          ),
        ],
      ),
    );
  }
}

class _DiaDaRealidadeTela extends StatelessWidget {
  const _DiaDaRealidadeTela({
    required this.api,
    required this.usuarioId,
    required this.vida,
    required this.dia,
    required this.abrir,
  });

  final ParallelMeApi api;
  final String usuarioId;
  final Dados vida;
  final DateTime dia;
  final Future<void> Function(Dados) abrir;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(dataPreferida(context, dia))),
    body: ListaPaginada(
      api: api,
      rota: _rotaAtividade(vida, dia, dia),
      vazia: 'Nenhum item na linha do tempo neste dia.',
      cabecalho: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                vida['nome'] as String,
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              const SizedBox(height: 8),
              OutlinedButton.icon(
                onPressed: () => abrir(vida),
                icon: const Icon(Icons.open_in_new_rounded),
                label: const Text('Abrir realidade'),
              ),
            ],
          ),
        ),
      ],
      montar: (itens) => Column(
        children: [for (final item in itens) _cartaoItem(context, item)],
      ),
    ),
  );

  Widget _cartaoItem(BuildContext context, Dados item) {
    final (tipo, icone) = switch (item['tipo']) {
      'historia' => ('História', Icons.auto_stories_outlined),
      'memoria' => ('Memória', Icons.bookmark_outline),
      _ => ('Marco', Icons.flag_outlined),
    };
    return Card(
      child: ListTile(
        leading: Icon(icone, color: ciano),
        title: Text(item['titulo'] as String),
        subtitle: Text(tipo),
        trailing: const Icon(Icons.chevron_right_rounded),
        onTap: () => _abrirItem(context, item),
      ),
    );
  }

  Future<void> _abrirItem(BuildContext context, Dados item) =>
      _abrirItemAtividade(context, api, usuarioId, vida, item);
}

Future<void> _abrirItemAtividade(
  BuildContext context,
  ParallelMeApi api,
  String usuarioId,
  Dados vida,
  Dados item,
) => Navigator.of(context).push<void>(
  MaterialPageRoute(
    builder: (_) {
      final id = Uri.encodeComponent(item['itemId'] as String);
      final rotaVida = "api/vidas/${vida['vidaId']}";
      if (item['tipo'] == 'marco') {
        return _MarcoDoDiaTela(
          api: api,
          rota: '$rotaVida/linha-tempo/marcos/$id',
        );
      }
      final tipo = item['tipo'] == 'historia'
          ? TipoRegistro.historia
          : TipoRegistro.memoria;
      return RegistroTela(
        api: api,
        tipo: tipo,
        rota: '$rotaVida/${tipo.rota}/$id',
        edita: false,
        usuarioId: usuarioId,
        categorias: const [],
      );
    },
  ),
);

class _CompararSemanasTela extends StatefulWidget {
  const _CompararSemanasTela({
    required this.api,
    required this.vidas,
    required this.hoje,
  });
  final ParallelMeApi api;
  final List<Dados> vidas;
  final DateTime hoje;

  @override
  State<_CompararSemanasTela> createState() => _CompararSemanasTelaState();
}

class _CompararSemanasTelaState extends State<_CompararSemanasTela> {
  late final _segunda = widget.hoje.subtract(
    Duration(days: widget.hoje.weekday - 1),
  );
  late final _anterior = _segunda.subtract(const Duration(days: 14));
  late Future<List<_AtividadeRealidade>> _dados = _carregar();

  Future<List<_AtividadeRealidade>> _carregar() => _carregarAtividade(
    widget.api,
    widget.vidas,
    _anterior,
    _segunda.subtract(const Duration(days: 1)),
  );

  void _recarregar() => setState(() => _dados = _carregar());

  @override
  Widget build(BuildContext context) {
    final ultima = _segunda.subtract(const Duration(days: 7));
    final fimAnterior = ultima.subtract(const Duration(days: 1));
    final fimUltima = _segunda.subtract(const Duration(days: 1));
    final corte = diaIso(ultima);
    return Scaffold(
      appBar: AppBar(title: const Text('Comparar semanas completas')),
      body: Leitura(
        futuro: _dados,
        recarregar: _recarregar,
        montar: (atividades) => ColunaCentral(
          largura: 780,
          children: [
            Text(
              'Itens na linha do tempo',
              style: Theme.of(context).textTheme.headlineSmall,
            ),
            const SizedBox(height: 8),
            Text(
              'Semana anterior · ${_rotuloPeriodo(context, _anterior, fimAnterior)}',
            ),
            Text(
              'Última semana · ${_rotuloPeriodo(context, ultima, fimUltima)}',
            ),
            const SizedBox(height: 14),
            for (final atividade in atividades)
              Card(
                child: ListTile(
                  title: Text(atividade.vida['nome'] as String),
                  subtitle: atividade.dias == null
                      ? const Text('Consulta indisponível')
                      : Text(
                          'Anterior: ${_somarPeriodo(atividade.dias!, corte, anterior: true)} · '
                          'Última: ${_somarPeriodo(atividade.dias!, corte, anterior: false)}',
                        ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

int _somarPeriodo(
  Map<String, int> dias,
  String corte, {
  required bool anterior,
}) => dias.entries
    .where((dia) => (dia.key.compareTo(corte) < 0) == anterior)
    .fold<int>(0, (soma, dia) => soma + dia.value);

class _MissoesDoPeriodoTela extends StatelessWidget {
  const _MissoesDoPeriodoTela({
    required this.api,
    required this.inicio,
    required this.fim,
  });

  final ParallelMeApi api;
  final DateTime inicio;
  final DateTime fim;

  @override
  Widget build(BuildContext context) {
    final de = criarNoFusoPreferido(
      context,
      inicio,
      const TimeOfDay(hour: 0, minute: 0),
    );
    final antesDe = criarNoFusoPreferido(
      context,
      fim.add(const Duration(days: 1)),
      const TimeOfDay(hour: 0, minute: 0),
    );
    final rota = Uri(
      path: 'api/missoes',
      queryParameters: {
        'status': '3',
        'conclusaoDe': de.toUtc().toIso8601String(),
        'conclusaoAntesDe': antesDe.toUtc().toIso8601String(),
      },
    ).toString();
    return Scaffold(
      appBar: AppBar(title: const Text('Missões concluídas')),
      body: ListaPaginada(
        api: api,
        rota: rota,
        vazia: 'Você não concluiu missões neste período.',
        cabecalho: [
          Text(
            _rotuloPeriodo(context, inicio, fim),
            style: Theme.of(context).textTheme.titleLarge,
          ),
        ],
        montar: (itens) => Column(
          children: [
            for (final item in itens)
              Card(
                child: ListTile(
                  leading: const Icon(Icons.check_circle_outline, color: ciano),
                  title: Text(item['titulo'] as String),
                  subtitle: Text(
                    horarioFormatado(context, item['dataConclusao'] as String),
                  ),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () =>
                      abrirMissao(context, api, item['missaoId'] as String),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

class _MarcoDoDiaTela extends StatefulWidget {
  const _MarcoDoDiaTela({required this.api, required this.rota});

  final ParallelMeApi api;
  final String rota;

  @override
  State<_MarcoDoDiaTela> createState() => _MarcoDoDiaTelaState();
}

class _MarcoDoDiaTelaState extends State<_MarcoDoDiaTela> {
  late Future<Dados> _marco = widget.api.obter(widget.rota);

  void _recarregar() => setState(() => _marco = widget.api.obter(widget.rota));

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Marco da realidade')),
    body: Leitura(
      futuro: _marco,
      recarregar: _recarregar,
      montar: (item) => ColunaCentral(
        largura: 720,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Icon(Icons.flag_outlined, color: ciano, size: 34),
                const SizedBox(height: 12),
                Text(
                  item['titulo'] as String,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 8),
                Text(
                  dataPreferida(
                    context,
                    DateTime.parse(item['dataMarco'] as String),
                  ),
                ),
                if (item['descricao'] case final String descricao
                    when descricao.trim().isNotEmpty) ...[
                  const SizedBox(height: 12),
                  SelectableText(descricao),
                ],
              ],
            ),
          ),
        ],
      ),
    ),
  );
}
