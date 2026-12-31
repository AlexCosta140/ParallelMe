part of 'registros_vida.dart';

class _FiltroRegistros {
  const _FiltroRegistros({
    this.busca = '',
    this.categoria,
    this.categoriaNome,
    this.de,
    this.ate,
    this.importancia,
  });

  final String busca;
  final String? categoria;
  final String? categoriaNome;
  final DateTime? de;
  final DateTime? ate;
  final int? importancia;

  Map<String, String> get parametros => {
    if (busca.isNotEmpty) 'busca': busca,
    if (categoria case final String id) 'categoria': id,
    if (de case final DateTime dia) 'de': diaIso(dia),
    if (ate case final DateTime dia) 'ate': diaIso(dia),
    if (importancia case final int nivel) 'importancia': '$nivel',
  };
}

class _FiltrarRegistrosTela extends StatefulWidget {
  const _FiltrarRegistrosTela({
    required this.api,
    required this.rota,
    required this.tipo,
    required this.inicial,
  });

  final ParallelMeApi api;
  final String rota;
  final TipoRegistro tipo;
  final _FiltroRegistros inicial;

  @override
  State<_FiltrarRegistrosTela> createState() => _FiltrarRegistrosTelaState();
}

class _FiltrarRegistrosTelaState extends State<_FiltrarRegistrosTela> {
  late final _busca = TextEditingController(text: widget.inicial.busca);
  late String? _categoria = widget.inicial.categoria;
  late String? _categoriaNome = widget.inicial.categoriaNome;
  late DateTime? _de = widget.inicial.de;
  late DateTime? _ate = widget.inicial.ate;
  late int? _importancia = widget.inicial.importancia;
  String? _erro;

  @override
  void dispose() {
    _busca.dispose();
    super.dispose();
  }

  Future<void> _escolherCategoria() async {
    final categoria = await Navigator.of(context).push<Dados>(
      MaterialPageRoute(
        builder: (_) => EscolherCategoriaRegistroTela(
          api: widget.api,
          rota: '${widget.rota}/categorias?incluirInativas=true',
        ),
      ),
    );
    if (categoria != null && mounted) {
      setState(() {
        _categoria = categoria['categoriaId'] as String?;
        _categoriaNome = categoria['nome'] as String?;
      });
    }
  }

  Future<void> _escolherData(bool inicio) async {
    final escolhida = await escolherPrazo(context, inicio ? _de : _ate);
    if (escolhida == null || !mounted) return;
    setState(() {
      if (inicio) {
        _de = escolhida;
      } else {
        _ate = escolhida;
      }
      _erro = null;
    });
  }

  void _aplicar() {
    final de = _de;
    final ate = _ate;
    if (de != null && ate != null && de.isAfter(ate)) {
      setState(
        () => _erro = 'A data inicial deve ser anterior ou igual à final.',
      );
      return;
    }
    Navigator.of(context).pop(
      _FiltroRegistros(
        busca: _busca.text.trim(),
        categoria: _categoria,
        categoriaNome: _categoriaNome,
        de: de,
        ate: ate,
        importancia: _importancia,
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text('Filtrar ${widget.tipo.plural}')),
    body: ColunaCentral(
      largura: 660,
      children: [
        TextField(
          controller: _busca,
          textInputAction: TextInputAction.search,
          maxLength: 120,
          onSubmitted: (_) => _aplicar(),
          decoration: const InputDecoration(labelText: 'Buscar no texto'),
        ),
        ListTile(
          title: const Text('Categoria'),
          subtitle: Text(_categoriaNome ?? 'Todas'),
          trailing: const Icon(Icons.chevron_right_rounded),
          onTap: _escolherCategoria,
        ),
        for (final (inicio, titulo, data) in [
          (true, 'A partir de', _de),
          (false, 'Até', _ate),
        ])
          ListTile(
            title: Text(titulo),
            subtitle: Text(
              data == null ? 'Sem limite' : dataPreferida(context, data),
            ),
            onTap: () => _escolherData(inicio),
            trailing: data == null
                ? const Icon(Icons.event_outlined)
                : IconButton(
                    tooltip: 'Limpar data',
                    onPressed: () => setState(() {
                      if (inicio) {
                        _de = null;
                      } else {
                        _ate = null;
                      }
                      _erro = null;
                    }),
                    icon: const Icon(Icons.clear_rounded),
                  ),
          ),
        if (widget.tipo == TipoRegistro.memoria) ...[
          const SizedBox(height: 12),
          DropdownButtonFormField<int>(
            initialValue: _importancia ?? 0,
            decoration: const InputDecoration(labelText: 'Importância'),
            items: const [
              DropdownMenuItem(value: 0, child: Text('Todas')),
              DropdownMenuItem(value: 1, child: Text('Baixa')),
              DropdownMenuItem(value: 2, child: Text('Média')),
              DropdownMenuItem(value: 3, child: Text('Alta')),
            ],
            onChanged: (valor) =>
                setState(() => _importancia = valor == 0 ? null : valor),
          ),
        ],
        if (_erro case final String erro) Aviso(erro, erro: true),
        const SizedBox(height: 14),
        FilledButton(onPressed: _aplicar, child: const Text('Aplicar filtros')),
        TextButton(
          onPressed: () => Navigator.of(context).pop(const _FiltroRegistros()),
          child: const Text('Remover todos os filtros'),
        ),
      ],
    ),
  );
}

class EscolherCategoriaRegistroTela extends StatelessWidget {
  const EscolherCategoriaRegistroTela({
    super.key,
    required this.api,
    required this.rota,
  });

  final ParallelMeApi api;
  final String rota;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Categoria do filtro')),
    body: ListaPaginada(
      api: api,
      rota: rota,
      vazia: 'Nenhuma categoria cadastrada.',
      cabecalho: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(<String, dynamic>{}),
          child: const Text('Todas as categorias'),
        ),
      ],
      montar: (categorias) => Column(
        children: [
          for (final categoria in categorias)
            Card(
              child: ListTile(
                leading: const Icon(Icons.label_outline_rounded),
                title: Text(categoria['nome'] as String),
                subtitle: categoria['ativa'] == false
                    ? const Text('Inativa')
                    : null,
                onTap: () => Navigator.of(context).pop(categoria),
              ),
            ),
        ],
      ),
    ),
  );
}
