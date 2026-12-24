part of 'multiverso.dart';

enum _ConteudoEncontrado {
  historias('Histórias', Icons.auto_stories_outlined),
  memorias('Memórias', Icons.bookmark_outline),
  conversas('Conversas', Icons.forum_outlined);

  const _ConteudoEncontrado(this.rotulo, this.icone);
  final String rotulo;
  final IconData icone;
}

typedef _ResumoBusca = ({Dados vida, Dados? resultado});

class _BuscarMultiversoTela extends StatefulWidget {
  const _BuscarMultiversoTela({
    required this.api,
    required this.vidas,
    required this.usuario,
  });

  final ParallelMeApi api;
  final List<Dados> vidas;
  final String usuario;

  @override
  State<_BuscarMultiversoTela> createState() => _BuscarMultiversoTelaState();
}

class _BuscarMultiversoTelaState extends State<_BuscarMultiversoTela> {
  final _form = GlobalKey<FormState>();
  final _termo = TextEditingController();
  Set<String>? _escopo;
  DateTimeRange? _periodo;

  @override
  void dispose() {
    _termo.dispose();
    super.dispose();
  }

  Future<void> _selecionar() async {
    final selecionadas = await Navigator.of(context).push<Set<String>>(
      MaterialPageRoute(
        builder: (_) => _EscopoBuscaTela(vidas: widget.vidas, inicial: _escopo),
      ),
    );
    if (selecionadas != null && mounted) setState(() => _escopo = selecionadas);
  }

  Future<void> _selecionarPeriodo() async {
    final escolhido = await showDateRangePicker(
      context: context,
      firstDate: DateTime(1),
      lastDate: DateTime(9999, 12, 31),
      initialDateRange: _periodo,
    );
    if (escolhido != null && mounted) setState(() => _periodo = escolhido);
  }

  void _buscar() {
    if (!_form.currentState!.validate()) return;
    final termo = _termo.text.trim();
    final selecionadas = [
      for (final vida in widget.vidas)
        if (_escopo?.contains(vida['vidaId']) ?? true) vida,
    ];
    if (selecionadas.isEmpty) return;
    FocusScope.of(context).unfocus();
    Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _ResultadoMultiversoTela(
          api: widget.api,
          vidas: selecionadas,
          termo: termo,
          usuario: widget.usuario,
          periodo: _periodo,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Buscar no Multiverso')),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 720,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Icon(Icons.search, size: 36, color: ciano),
                const SizedBox(height: 12),
                Text(
                  'Encontre uma ideia, uma lembrança ou uma conversa',
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 16),
                TextFormField(
                  controller: _termo,
                  maxLength: 120,
                  textInputAction: TextInputAction.search,
                  decoration: const InputDecoration(
                    labelText: 'Termo da busca',
                  ),
                  validator: (valor) => (valor?.trim().length ?? 0) < 2
                      ? 'Digite pelo menos dois caracteres.'
                      : null,
                  onFieldSubmitted: (_) => _buscar(),
                ),
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  title: const Text('Período'),
                  subtitle: Text(
                    _periodo == null
                        ? 'Todas as datas'
                        : _rotuloPeriodo(
                            context,
                            _periodo!.start,
                            _periodo!.end,
                          ),
                  ),
                  onTap: _selecionarPeriodo,
                  trailing: _periodo == null
                      ? null
                      : IconButton(
                          onPressed: () => setState(() => _periodo = null),
                          tooltip: 'Limpar período',
                          icon: const Icon(Icons.close_rounded),
                        ),
                ),
                OutlinedButton.icon(
                  onPressed: _selecionar,
                  icon: const Icon(Icons.tune_rounded),
                  label: Text(
                    _escopo == null
                        ? 'Todas as realidades ativas'
                        : '${_escopo!.length} realidades selecionadas',
                  ),
                ),
              ],
            ),
          ),
          const SizedBox(height: 16),
          AcaoPrincipal('Buscar', ocupado: false, acao: _buscar),
        ],
      ),
    ),
  );
}

class _EscopoBuscaTela extends StatefulWidget {
  const _EscopoBuscaTela({required this.vidas, required this.inicial});
  final List<Dados> vidas;
  final Set<String>? inicial;

  @override
  State<_EscopoBuscaTela> createState() => _EscopoBuscaTelaState();
}

class _EscopoBuscaTelaState extends State<_EscopoBuscaTela> {
  late final Set<String> _selecionadas = {
    ...?widget.inicial,
    if (widget.inicial == null)
      for (final vida in widget.vidas) vida['vidaId'] as String,
  };

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Realidades da busca')),
    body: ColunaCentral(
      largura: 720,
      children: [
        TextButton(
          onPressed: () => setState(() {
            if (_selecionadas.length == widget.vidas.length) {
              _selecionadas.clear();
            } else {
              _selecionadas.addAll(
                widget.vidas.map((vida) => vida['vidaId'] as String),
              );
            }
          }),
          child: Text(
            _selecionadas.length == widget.vidas.length
                ? 'Limpar seleção'
                : 'Selecionar todas',
          ),
        ),
        for (final vida in widget.vidas)
          Card(
            child: CheckboxListTile(
              secondary: Icon(iconeVida(vida['icone']), color: ciano),
              title: Text(vida['nome'] as String),
              value: _selecionadas.contains(vida['vidaId']),
              onChanged: (marcada) => setState(() {
                final id = vida['vidaId'] as String;
                if (marcada == true) {
                  _selecionadas.add(id);
                } else {
                  _selecionadas.remove(id);
                }
              }),
            ),
          ),
        const SizedBox(height: 12),
        FilledButton(
          onPressed: _selecionadas.isEmpty
              ? null
              : () => Navigator.pop(context, Set<String>.of(_selecionadas)),
          child: const Text('Aplicar seleção'),
        ),
      ],
    ),
  );
}

class _ResultadoMultiversoTela extends StatefulWidget {
  const _ResultadoMultiversoTela({
    required this.api,
    required this.vidas,
    required this.termo,
    required this.usuario,
    required this.periodo,
  });

  final ParallelMeApi api;
  final List<Dados> vidas;
  final String termo;
  final DateTimeRange? periodo;
  final String usuario;

  @override
  State<_ResultadoMultiversoTela> createState() =>
      _ResultadoMultiversoTelaState();
}

class _ResultadoMultiversoTelaState extends State<_ResultadoMultiversoTela> {
  late Future<List<_ResumoBusca>> _dados = _buscar();

  Future<List<_ResumoBusca>> _buscar() async {
    final respostas = <_ResumoBusca>[];
    const simultaneas = 4;
    for (
      var inicio = 0;
      inicio < widget.vidas.length && mounted;
      inicio += simultaneas
    ) {
      respostas.addAll(
        await Future.wait(
          widget.vidas.skip(inicio).take(simultaneas).map((vida) async {
            final id = Uri.encodeComponent(vida['vidaId'] as String);
            try {
              final dados = await widget.api.obter(
                Uri(
                  path: 'api/vidas/$id/pesquisa/resumo',
                  queryParameters: {
                    'termo': widget.termo,
                    if (widget.periodo case final DateTimeRange periodo) ...{
                      'de': diaIso(periodo.start),
                      'ate': diaIso(periodo.end),
                    },
                  },
                ).toString(),
              );
              return (vida: vida, resultado: dados);
            } on Exception {
              return (vida: vida, resultado: null);
            }
          }),
        ),
      );
    }
    return respostas;
  }

  void _atualizar() => setState(() => _dados = _buscar());

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Resultados do Multiverso'),
      actions: [
        IconButton(
          onPressed: _atualizar,
          tooltip: 'Atualizar busca',
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final parcial = dados.any((item) => item.resultado == null);
        final encontrados = dados.where(
          (item) => _totalBusca(item.resultado) > 0,
        );
        return ColunaCentral(
          largura: 820,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    '“${widget.termo}”',
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  const SizedBox(height: 8),
                  Wrap(
                    spacing: 8,
                    children: [
                      for (final tipo in _ConteudoEncontrado.values)
                        ActionChip(
                          avatar: Icon(tipo.icone, size: 18),
                          label: Text(
                            '${tipo.rotulo} · ${dados.fold<int>(0, (soma, item) => soma + _contagemBusca(item.resultado, tipo))}',
                          ),
                          onPressed:
                              dados.any(
                                (item) =>
                                    _contagemBusca(item.resultado, tipo) > 0,
                              )
                              ? () async {
                                  await Navigator.of(context).push<void>(
                                    MaterialPageRoute(
                                      builder: (_) => _ResultadosPorTipoTela(
                                        api: widget.api,
                                        usuario: widget.usuario,
                                        dados: dados,
                                        termo: widget.termo,
                                        periodo: widget.periodo,
                                        tipo: tipo,
                                      ),
                                    ),
                                  );
                                  if (mounted) _atualizar();
                                }
                              : null,
                        ),
                    ],
                  ),
                ],
              ),
            ),
            const SizedBox(height: 14),
            if (parcial)
              const Aviso(
                'Algumas realidades estão indisponíveis. Atualize a busca para tentar novamente.',
              ),
            if (encontrados.isEmpty && !parcial)
              const Aviso('Nenhum resultado nas realidades selecionadas.'),
            for (final item in encontrados)
              Card(
                child: ListTile(
                  leading: Icon(iconeVida(item.vida['icone']), color: ciano),
                  title: Text(item.vida['nome'] as String),
                  subtitle: Text('${_totalBusca(item.resultado)} resultados'),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () async {
                    await Navigator.of(context).push<void>(
                      MaterialPageRoute(
                        builder: (_) => _ResultadoDaRealidadeTela(
                          api: widget.api,
                          usuario: widget.usuario,
                          resumo: item,
                          termo: widget.termo,
                          periodo: widget.periodo,
                        ),
                      ),
                    );
                    if (mounted) _atualizar();
                  },
                ),
              ),
            for (final item in dados.where((item) => item.resultado == null))
              ListTile(
                leading: const Icon(Icons.cloud_off_outlined),
                title: Text(item.vida['nome'] as String),
                subtitle: const Text('Consulta indisponível'),
              ),
          ],
        );
      },
    ),
  );
}

int _contagemBusca(Dados? dados, _ConteudoEncontrado tipo) =>
    dados?[tipo.name] as int? ?? 0;
int _totalBusca(Dados? dados) => _ConteudoEncontrado.values.fold(
  0,
  (soma, tipo) => soma + _contagemBusca(dados, tipo),
);

class _ResultadoDaRealidadeTela extends StatefulWidget {
  const _ResultadoDaRealidadeTela({
    required this.api,
    required this.usuario,
    required this.resumo,
    required this.termo,
    required this.periodo,
  });
  final ParallelMeApi api;
  final String usuario;
  final _ResumoBusca resumo;
  final String termo;
  final DateTimeRange? periodo;

  @override
  State<_ResultadoDaRealidadeTela> createState() =>
      _ResultadoDaRealidadeTelaState();
}

class _ResultadoDaRealidadeTelaState extends State<_ResultadoDaRealidadeTela> {
  bool _abrindo = false;
  String? _erro;

  Future<void> _abrir(_ConteudoEncontrado tipo) async {
    if (_abrindo) return;
    setState(() {
      _abrindo = true;
      _erro = null;
    });
    try {
      await _abrirResultadosDaVida(
        context,
        api: widget.api,
        usuario: widget.usuario,
        vida: widget.resumo.vida,
        tipo: tipo,
        termo: widget.termo,
        periodo: widget.periodo,
      );
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(widget.resumo.vida['nome'] as String)),
    body: ColunaCentral(
      largura: 720,
      children: [
        Text(
          'Resultados para “${widget.termo}”',
          style: Theme.of(context).textTheme.headlineSmall,
        ),
        const SizedBox(height: 12),
        if (_erro case final String erro) Aviso(erro, erro: true),
        if (_abrindo) const LinearProgressIndicator(),
        for (final tipo in _ConteudoEncontrado.values)
          Card(
            child: ListTile(
              leading: Icon(tipo.icone, color: ciano),
              title: Text(tipo.rotulo),
              subtitle: Text(
                '${_contagemBusca(widget.resumo.resultado, tipo)} resultados',
              ),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap:
                  _abrindo || _contagemBusca(widget.resumo.resultado, tipo) == 0
                  ? null
                  : () => _abrir(tipo),
            ),
          ),
      ],
    ),
  );
}

Future<void> _abrirResultadosDaVida(
  BuildContext context, {
  required ParallelMeApi api,
  required String usuario,
  required Dados vida,
  required _ConteudoEncontrado tipo,
  required String termo,
  required DateTimeRange? periodo,
}) async {
  final id = Uri.encodeComponent(vida['vidaId'] as String);
  final rota = 'api/vidas/$id';
  final dados = await api.obter('$rota/inicio');
  if (!context.mounted) return;
  final atual = objeto(dados['vida']);
  await Navigator.of(context).push<void>(
    MaterialPageRoute(
      builder: (_) => PesquisaVidaTela(
        api: api,
        rotaVida: rota,
        vidaNome: atual['nome'] as String,
        usuarioId: usuario,
        edita:
            atual['statusVida'] == 1 &&
            (atual['meuPapel'] == 1 || atual['meuPapel'] == 2),
        inicio: dados,
        termoInicial: termo,
        recursoInicial: tipo.name,
        periodoInicial: periodo,
      ),
    ),
  );
}

class _ResultadosPorTipoTela extends StatefulWidget {
  const _ResultadosPorTipoTela({
    required this.api,
    required this.usuario,
    required this.dados,
    required this.termo,
    required this.periodo,
    required this.tipo,
  });

  final ParallelMeApi api;
  final String usuario;
  final List<_ResumoBusca> dados;
  final String termo;
  final DateTimeRange? periodo;
  final _ConteudoEncontrado tipo;

  @override
  State<_ResultadosPorTipoTela> createState() => _ResultadosPorTipoTelaState();
}

class _ResultadosPorTipoTelaState extends State<_ResultadosPorTipoTela> {
  String? _abrindo;
  String? _erro;

  Future<void> _abrir(Dados vida) async {
    if (_abrindo != null) return;
    setState(() {
      _abrindo = vida['vidaId'] as String;
      _erro = null;
    });
    try {
      await _abrirResultadosDaVida(
        context,
        api: widget.api,
        usuario: widget.usuario,
        vida: vida,
        tipo: widget.tipo,
        termo: widget.termo,
        periodo: widget.periodo,
      );
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    final itens =
        widget.dados
            .where((item) => _contagemBusca(item.resultado, widget.tipo) > 0)
            .toList()
          ..sort(
            (a, b) => _contagemBusca(
              b.resultado,
              widget.tipo,
            ).compareTo(_contagemBusca(a.resultado, widget.tipo)),
          );
    return Scaffold(
      appBar: AppBar(title: Text('${widget.tipo.rotulo} no Multiverso')),
      body: ColunaCentral(
        largura: 720,
        children: [
          Text(
            'Resultados para “${widget.termo}”',
            style: Theme.of(context).textTheme.headlineSmall,
          ),
          const SizedBox(height: 12),
          if (_erro case final String erro) Aviso(erro, erro: true),
          for (final item in itens)
            Card(
              child: ListTile(
                leading: Icon(iconeVida(item.vida['icone']), color: ciano),
                title: Text(item.vida['nome'] as String),
                subtitle: Text(
                  '${_contagemBusca(item.resultado, widget.tipo)} resultados',
                ),
                trailing: _abrindo == item.vida['vidaId']
                    ? const SizedBox(
                        width: 20,
                        height: 20,
                        child: CircularProgressIndicator(strokeWidth: 2),
                      )
                    : const Icon(Icons.chevron_right_rounded),
                onTap: _abrindo == null ? () => _abrir(item.vida) : null,
              ),
            ),
        ],
      ),
    );
  }
}
