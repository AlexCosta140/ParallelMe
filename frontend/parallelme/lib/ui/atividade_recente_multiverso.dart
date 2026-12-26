part of 'multiverso.dart';

enum _FiltroAtividadeRecente {
  todos('Tudo', null),
  historias('Histórias', 'historia'),
  memorias('Memórias', 'memoria'),
  marcos('Marcos', 'marco');

  const _FiltroAtividadeRecente(this.rotulo, this.tipo);
  final String rotulo;
  final String? tipo;
}

typedef _ItemAtividadeRecente = ({Dados vida, Dados item});
typedef _ResultadoAtividadeRecente =
    ({List<_ItemAtividadeRecente> itens, int indisponiveis});

class _AtividadeRecenteTela extends StatefulWidget {
  const _AtividadeRecenteTela({
    required this.api,
    required this.usuarioId,
    required this.vidas,
  });

  final ParallelMeApi api;
  final String usuarioId;
  final List<Dados> vidas;

  @override
  State<_AtividadeRecenteTela> createState() => _AtividadeRecenteTelaState();
}

class _AtividadeRecenteTelaState extends State<_AtividadeRecenteTela> {
  static const _limite = 20;
  int _consulta = 0;
  _FiltroAtividadeRecente _filtro = _FiltroAtividadeRecente.todos;
  late Future<_ResultadoAtividadeRecente> _dados = _carregar();

  Future<_ResultadoAtividadeRecente> _carregar() async {
    final consulta = ++_consulta;
    final agora = noFusoPreferido(context, DateTime.now());
    final hoje = DateTime.utc(agora.year, agora.month, agora.day);
    final inicio = hoje.subtract(const Duration(days: 6));
    final tipo = _filtro.tipo;
    final itens = <_ItemAtividadeRecente>[];
    var indisponiveis = 0;
    const simultaneas = 4;

    for (var i = 0;
        i < widget.vidas.length && mounted && consulta == _consulta;
        i += simultaneas) {
      await Future.wait(widget.vidas.skip(i).take(simultaneas).map((vida) async {
        final rota = Uri.parse(_rotaAtividade(vida, inicio, hoje));
        try {
          final registros = await widget.api.listar(
            rota.replace(queryParameters: {
              ...rota.queryParameters,
              if (tipo != null) 'tipo': tipo,
            }).toString(),
          );
          itens.addAll(registros.map((item) => (vida: vida, item: item)));
        } on Exception {
          indisponiveis++;
        }
      }));
    }

    itens.sort((a, b) {
      final data = (b.item['dia'] as String).compareTo(a.item['dia'] as String);
      if (data != 0) return data;
      return (a.item['itemId'] as String).compareTo(b.item['itemId'] as String);
    });
    return (itens: itens.take(_limite).toList(), indisponiveis: indisponiveis);
  }

  void _atualizar() => setState(() => _dados = _carregar());

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Atividade recente'),
      actions: [
        IconButton(
          onPressed: _atualizar,
          icon: const Icon(Icons.refresh_rounded),
          tooltip: 'Atualizar atividade',
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) => ColunaCentral(
        largura: 820,
        children: [
          const Text('Até 20 registros dos últimos sete dias.'),
          const SizedBox(height: 12),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              for (final filtro in _FiltroAtividadeRecente.values)
                ChoiceChip(
                  label: Text(filtro.rotulo),
                  selected: filtro == _filtro,
                  onSelected: (selecionado) {
                    if (selecionado && filtro != _filtro) {
                      setState(() {
                        _filtro = filtro;
                        _dados = _carregar();
                      });
                    }
                  },
                ),
            ],
          ),
          if (dados.indisponiveis > 0)
            Aviso(
              dados.indisponiveis == widget.vidas.length
                  ? 'Não foi possível consultar a atividade. Tente atualizar.'
                  : 'A lista inclui somente as realidades que puderam ser consultadas.',
            ),
          if (dados.itens.isEmpty && dados.indisponiveis == 0)
            const Aviso('Nenhum registro encontrado neste período.'),
          for (final (:vida, :item) in dados.itens)
            Card(
              child: ListTile(
                leading: Icon(
                  switch (item['tipo']) {
                    'historia' => Icons.auto_stories_outlined,
                    'memoria' => Icons.bookmark_outline,
                    _ => Icons.flag_outlined,
                  },
                  color: ciano,
                ),
                title: Text(item['titulo'] as String),
                subtitle: Text(
                  "${vida['nome']} · ${dataPreferida(context, DateTime.parse(item['dia'] as String))}",
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrirItemAtividade(
                  context,
                  widget.api,
                  widget.usuarioId,
                  vida,
                  item,
                ),
              ),
            ),
        ],
      ),
    ),
  );
}
