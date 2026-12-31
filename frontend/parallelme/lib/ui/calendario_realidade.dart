part of 'linha_tempo.dart';

class _CalendarioRealidade extends StatefulWidget {
  const _CalendarioRealidade({
    required this.api,
    required this.rota,
    required this.abrir,
  });
  final ParallelMeApi api;
  final String rota;
  final Future<void> Function(Dados) abrir;

  @override
  State<_CalendarioRealidade> createState() => _CalendarioRealidadeState();
}

class _CalendarioRealidadeState extends State<_CalendarioRealidade> {
  late DateTime _mes = DateTime(DateTime.now().year, DateTime.now().month);
  late Future<List<Dados>> _dias = _carregar();

  Future<List<Dados>> _carregar() {
    final fim = DateTime(_mes.year, _mes.month + 1, 0);
    return widget.api.listar(
      '${widget.rota}/dias?de=${_iso(_mes)}&ate=${_iso(fim)}',
    );
  }

  void _mover(int delta) => setState(() {
    _mes = DateTime(_mes.year, _mes.month + delta);
    _dias = _carregar();
  });

  Future<void> _abrirDia(DateTime dia) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _RegistrosDoDia(
          api: widget.api,
          rota: widget.rota,
          dia: dia,
          abrir: widget.abrir,
        ),
      ),
    );
    if (mounted) _mover(0);
  }

  @override
  Widget build(BuildContext context) {
    final formato = MaterialLocalizations.of(context);
    final inicioSemana = formato.firstDayOfWeekIndex;
    final deslocamento = (_mes.weekday % 7 - inicioSemana + 7) % 7;
    final ultimoDia = DateTime(_mes.year, _mes.month + 1, 0).day;
    return Scaffold(
      appBar: AppBar(title: const Text('Calendário da realidade')),
      body: ColunaCentral(
        largura: 700,
        children: [
          PainelCosmos(
            padding: const EdgeInsets.all(8),
            child: Row(
              children: [
                IconButton(
                  tooltip: 'Mês anterior',
                  onPressed: _mes.year == 1 && _mes.month == 1
                      ? null
                      : () => _mover(-1),
                  icon: const Icon(Icons.chevron_left_rounded),
                ),
                Expanded(
                  child: Text(
                    formato.formatMonthYear(_mes),
                    textAlign: TextAlign.center,
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                ),
                IconButton(
                  tooltip: 'Próximo mês',
                  onPressed: _mes.year == 9999 && _mes.month == 12
                      ? null
                      : () => _mover(1),
                  icon: const Icon(Icons.chevron_right_rounded),
                ),
              ],
            ),
          ),
          FutureBuilder<List<Dados>>(
            future: _dias,
            builder: (context, estado) {
              if (estado.connectionState != ConnectionState.done)
                return const LinearProgressIndicator();
              if (estado.hasError) {
                return Column(
                  children: [
                    Aviso(erroVisivel(estado.error), erro: true),
                    TextButton(
                      onPressed: () => _mover(0),
                      child: const Text('Tentar novamente'),
                    ),
                  ],
                );
              }
              final totais = {
                for (final dia in estado.data!)
                  dia['dia'] as String: dia['total'] as int,
              };
              return Column(
                children: [
                  const SizedBox(height: 12),
                  Row(
                    children: [
                      for (var coluna = 0; coluna < 7; coluna++)
                        Expanded(
                          child: Center(
                            child: Text(
                              formato.narrowWeekdays[(inicioSemana + coluna) %
                                  7],
                            ),
                          ),
                        ),
                    ],
                  ),
                  for (
                    var semana = 0;
                    semana * 7 < ultimoDia + deslocamento;
                    semana++
                  )
                    Row(
                      children: [
                        for (var coluna = 0; coluna < 7; coluna++)
                          Expanded(
                            child: _celula(
                              semana * 7 + coluna + 1 - deslocamento,
                              ultimoDia,
                              totais,
                            ),
                          ),
                      ],
                    ),
                  if (totais.isEmpty) const Aviso('Nenhum registro neste mês.'),
                ],
              );
            },
          ),
        ],
      ),
    );
  }

  Widget _celula(int numero, int ultimoDia, Map<String, int> totais) {
    if (numero < 1 || numero > ultimoDia) return const SizedBox.shrink();
    final dia = DateTime(_mes.year, _mes.month, numero);
    final total = totais[_iso(dia)] ?? 0;
    final rotulo =
        '${dataPreferida(context, dia)}, $total ${total == 1 ? 'registro' : 'registros'}';
    return Semantics(
      label: rotulo,
      button: true,
      child: ExcludeSemantics(
        child: InkWell(
          onTap: () => _abrirDia(dia),
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 52),
            child: Column(
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                Text('$numero'),
                if (total > 0)
                  Text(
                    '$total',
                    style: const TextStyle(
                      color: ciano,
                      fontWeight: FontWeight.bold,
                    ),
                  ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _RegistrosDoDia extends StatefulWidget {
  const _RegistrosDoDia({
    required this.api,
    required this.rota,
    required this.dia,
    required this.abrir,
  });
  final ParallelMeApi api;
  final String rota;
  final DateTime dia;
  final Future<void> Function(Dados) abrir;

  @override
  State<_RegistrosDoDia> createState() => _RegistrosDoDiaState();
}

class _RegistrosDoDiaState extends State<_RegistrosDoDia> {
  int _versao = 0;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(dataPreferida(context, widget.dia))),
    body: ListaPaginada(
      api: widget.api,
      rota: '${widget.rota}?de=${_iso(widget.dia)}&ate=${_iso(widget.dia)}',
      versao: _versao,
      vazia: 'Nenhum registro neste dia.',
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                title: Text(item['titulo'] as String),
                subtitle: Text(switch (item['tipo']) {
                  'historia' => 'História',
                  'memoria' => 'Memória',
                  _ => 'Marco pessoal',
                }),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () async {
                  await widget.abrir(item);
                  if (mounted) setState(() => _versao++);
                },
              ),
            ),
        ],
      ),
    ),
  );
}

class _ProximosMarcos extends StatefulWidget {
  const _ProximosMarcos({
    required this.api,
    required this.rota,
    required this.abrir,
  });
  final ParallelMeApi api;
  final String rota;
  final Future<void> Function(String) abrir;

  @override
  State<_ProximosMarcos> createState() => _ProximosMarcosState();
}

class _ProximosMarcosState extends State<_ProximosMarcos> {
  late Future<List<Dados>> _dados = _carregar();
  Future<List<Dados>> _carregar() =>
      widget.api.listar('${widget.rota}/marcos/proximos');

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Próximos marcos')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (marcos) => ColunaCentral(
        largura: 740,
        children: [
          if (marcos.isEmpty) const Aviso('Nenhum próximo marco pessoal.'),
          for (final marco in marcos)
            Card(
              child: ListTile(
                leading: const Icon(Icons.flag_outlined, color: ciano),
                title: Text(marco['titulo'] as String),
                subtitle: Text(
                  dataPreferida(
                    context,
                    DateTime.parse(marco['dataMarco'] as String),
                  ),
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () async {
                  await widget.abrir(marco['marcoId'] as String);
                  if (mounted) setState(() => _dados = _carregar());
                },
              ),
            ),
        ],
      ),
    ),
  );
}
