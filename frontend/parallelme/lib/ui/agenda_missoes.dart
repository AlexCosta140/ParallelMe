part of 'missoes.dart';

enum _AbaAgenda {
  prazos('Próximos prazos'),
  vencidas('Vencidas'),
  lembretes('Lembretes');

  const _AbaAgenda(this.rotulo);
  final String rotulo;
}

class AgendaMultiversoTela extends StatefulWidget {
  const AgendaMultiversoTela({super.key, required this.api});

  final ParallelMeApi api;

  @override
  State<AgendaMultiversoTela> createState() => _AgendaMultiversoTelaState();
}

class _AgendaMultiversoTelaState extends State<AgendaMultiversoTela> {
  _AbaAgenda _aba = _AbaAgenda.prazos;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Agenda de missões')),
    body: Column(
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
          child: Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              for (final aba in _AbaAgenda.values)
                ChoiceChip(
                  label: Text(aba.rotulo),
                  selected: aba == _aba,
                  onSelected: (valor) {
                    if (valor) setState(() => _aba = aba);
                  },
                ),
            ],
          ),
        ),
        Expanded(
          child: KeyedSubtree(
            key: ValueKey(_aba),
            child: switch (_aba) {
              _AbaAgenda.prazos => _MissoesPorPrazo(
                api: widget.api,
                filtro: _FiltroPrazo.proximas,
                embutida: true,
              ),
              _AbaAgenda.vencidas => _MissoesPorPrazo(
                api: widget.api,
                filtro: _FiltroPrazo.vencidas,
                embutida: true,
              ),
              _AbaAgenda.lembretes => _AgendaMissoes(
                api: widget.api,
                embutida: true,
              ),
            },
          ),
        ),
      ],
    ),
  );
}

class _CartaoMissao extends StatelessWidget {
  const _CartaoMissao({required this.item, required this.abrir});
  final Dados item;
  final ValueChanged<String> abrir;

  @override
  Widget build(BuildContext context) => Card(
    child: ListTile(
      leading: Icon(Icons.flag_outlined, color: _cores[item['statusMissao']]),
      title: Text(item['titulo'] as String),
      subtitle: Text(
        [
          _status[item['statusMissao']] ?? 'Status indisponível',
          if (item['prazo'] case final String dia)
            'Prazo ${prazoFormatado(context, dia)}',
        ].join(' · '),
      ),
      trailing: const Icon(Icons.chevron_right_rounded),
      onTap: () => abrir(item['missaoId'] as String),
    ),
  );
}

enum _FiltroPrazo {
  vencidas('VENCIDO', 'Missões vencidas', 'Nenhuma missão vencida.'),
  proximas(
    'PROXIMOS_7_DIAS',
    'Próximos prazos',
    'Nenhuma missão com prazo nos próximos sete dias.',
  );

  const _FiltroPrazo(this.codigo, this.titulo, this.vazia);
  final String codigo;
  final String titulo;
  final String vazia;
}

class _MissoesPorPrazo extends StatefulWidget {
  const _MissoesPorPrazo({
    required this.api,
    required this.filtro,
    this.embutida = false,
  });
  final ParallelMeApi api;
  final _FiltroPrazo filtro;
  final bool embutida;

  @override
  State<_MissoesPorPrazo> createState() => _MissoesPorPrazoState();
}

class _MissoesPorPrazoState extends State<_MissoesPorPrazo> {
  int _versao = 0;

  Future<void> _abrir(String id) async {
    await abrirMissao(context, widget.api, id);
    if (mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) {
    final lista = ListaPaginada(
      api: widget.api,
      rota: '$_rotaMissoes?filtroPrazo=${widget.filtro.codigo}',
      versao: _versao,
      vazia: widget.filtro.vazia,
      montar: (itens) => Column(
        children: [
          for (final item in itens) _CartaoMissao(item: item, abrir: _abrir),
        ],
      ),
    );
    if (widget.embutida) return lista;
    return Scaffold(
      appBar: AppBar(
        title: Text(widget.filtro.titulo),
        actions: [
          IconButton(
            onPressed: () => setState(() => _versao++),
            tooltip: 'Atualizar lista',
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: lista,
    );
  }
}

class _AgendaMissoes extends StatefulWidget {
  const _AgendaMissoes({required this.api, this.embutida = false});
  final ParallelMeApi api;
  final bool embutida;

  @override
  State<_AgendaMissoes> createState() => _AgendaMissoesState();
}

class _AgendaMissoesState extends State<_AgendaMissoes> {
  int _versao = 0;

  Future<void> _abrir(Dados item) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _DetalheLembreteAgenda(
          api: widget.api,
          missao: item['missaoId'] as String,
          lembrete: item['lembreteId'] as String,
        ),
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) {
    final lista = ListaPaginada(
      api: widget.api,
      rota: '$_rotaMissoes/lembretes/proximos',
      versao: _versao,
      vazia: 'Nenhum lembrete pendente em suas missões ativas.',
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                leading: const Icon(
                  Icons.notifications_outlined,
                  color: violeta,
                ),
                title: Text(
                  item['tituloMissao'] as String? ?? 'Lembrete de missão',
                ),
                subtitle: Text(
                  horarioFormatado(context, item['agendadoEm'] as String),
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(item),
              ),
            ),
        ],
      ),
    );
    if (widget.embutida) return lista;
    return Scaffold(
      appBar: AppBar(
        title: Text('Agenda de lembretes'),
        actions: [
          IconButton(
            onPressed: () => setState(() => _versao++),
            tooltip: 'Atualizar lista',
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: lista,
    );
  }
}

class _DetalheLembreteAgenda extends StatefulWidget {
  const _DetalheLembreteAgenda({
    required this.api,
    required this.missao,
    required this.lembrete,
  });
  final ParallelMeApi api;
  final String missao;
  final String lembrete;

  @override
  State<_DetalheLembreteAgenda> createState() => _DetalheLembreteAgendaState();
}

class _DetalheLembreteAgendaState extends State<_DetalheLembreteAgenda> {
  String get _rota =>
      '$_rotaMissoes/${Uri.encodeComponent(widget.missao)}/lembretes';
  String get _caminho => '$_rota/${Uri.encodeComponent(widget.lembrete)}';
  late Future<Dados> _dados = widget.api.obter(_caminho);
  bool _ocupada = false;
  String? _erro;

  void _atualizar() => setState(() {
    _erro = null;
    _dados = widget.api.obter(_caminho);
  });

  Future<void> _reagendar(Dados item) async {
    final mudou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) =>
            EditorLembreteTela(api: widget.api, rota: _rota, atual: item),
      ),
    );
    if (mounted && mudou == true) _atualizar();
  }

  Future<void> _cancelar(Dados item) async {
    final confirmou = await revisarAcao(
      context,
      titulo: 'Cancelar lembrete',
      item: 'Lembrete da missão',
      efeito: 'O lembrete deixará de ser enviado.',
      confirmar: 'Confirmar cancelamento',
      icone: Icons.notifications_off_outlined,
      dados: [
        (
          'Horário agendado',
          horarioFormatado(context, item['agendadoEm'] as String),
        ),
      ],
    );
    if (!confirmou || !mounted || _ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await widget.api.excluir(_caminho, versao: item['versao'] as String);
      if (mounted) _atualizar();
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupada = false);
    }
  }

  Future<void> _irParaMissao() async {
    await abrirMissao(context, widget.api, widget.missao);
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Detalhe do lembrete')),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (item) => ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  item['tituloMissao'] as String? ?? 'Lembrete de missão',
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                const SizedBox(height: 8),
                Text(horarioFormatado(context, item['agendadoEm'] as String)),
                Text(situacaoLembrete(item['situacao'])),
                if (item['finalizadoEm'] case final String data)
                  Text('Finalizado em ${horarioFormatado(context, data)}'),
                Wrap(
                  spacing: 8,
                  children: [
                    TextButton(
                      onPressed: _ocupada ? null : _irParaMissao,
                      child: const Text('Abrir missão'),
                    ),
                    if (item['situacao'] == 'PENDENTE') ...[
                      TextButton(
                        onPressed: _ocupada ? null : () => _reagendar(item),
                        child: const Text('Reagendar'),
                      ),
                      TextButton(
                        onPressed: _ocupada ? null : () => _cancelar(item),
                        child: const Text('Cancelar lembrete'),
                      ),
                    ],
                  ],
                ),
              ],
            ),
          ),
          if (_ocupada) const LinearProgressIndicator(),
          if (_erro case final String erro) Aviso(erro, erro: true),
        ],
      ),
    ),
  );
}
