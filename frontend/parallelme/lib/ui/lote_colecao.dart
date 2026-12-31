part of 'registros_vida.dart';

typedef _EntradaLoteColecao = ({TipoRegistro tipo, String id, String titulo});

class _SelecionarLoteColecaoTela extends StatefulWidget {
  const _SelecionarLoteColecaoTela({
    required this.biblioteca,
    required this.rotaColecao,
    required this.nome,
  });

  final ColecoesRegistrosTela biblioteca;
  final String rotaColecao;
  final String nome;

  @override
  State<_SelecionarLoteColecaoTela> createState() =>
      _SelecionarLoteColecaoTelaState();
}

class _SelecionarLoteColecaoTelaState
    extends State<_SelecionarLoteColecaoTela> {
  final _selecionados = <(TipoRegistro, String), _EntradaLoteColecao>{};
  TipoRegistro _tipo = TipoRegistro.historia;
  String _busca = '';
  static const _limite = 20;

  void _alternar(Dados item) {
    final id = item[_tipo.chave] as String;
    final chave = (_tipo, id);
    setState(() {
      if (_selecionados.containsKey(chave)) {
        _selecionados.remove(chave);
      } else if (_selecionados.length < _limite) {
        _selecionados[chave] = (
          tipo: _tipo,
          id: id,
          titulo: item['titulo'] as String,
        );
      }
    });
  }

  Future<void> _continuar() async {
    final mudou = await _abrirRegistroTela<bool>(
      context,
      _RevisarLoteColecaoTela(
        api: widget.biblioteca.api,
        rota: widget.rotaColecao,
        nome: widget.nome,
        itens: _selecionados.values.toList(),
      ),
    );
    if (mounted && mudou == true) Navigator.pop(context, true);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Selecionar registros para a coleção')),
    body: ListaPaginada(
      api: widget.biblioteca.api,
      rota: Uri(
        path: '${widget.biblioteca.rotaVida}/${_tipo.rota}',
        queryParameters: {if (_busca.isNotEmpty) 'busca': _busca},
      ).toString(),
      tamanhoPagina: 20,
      vazia: 'Nenhum registro encontrado.',
      cabecalho: [
        Text(widget.nome, style: Theme.of(context).textTheme.headlineSmall),
        const SizedBox(height: 12),
        SegmentedButton<TipoRegistro>(
          segments: const [
            ButtonSegment(
              value: TipoRegistro.historia,
              label: Text('Histórias'),
            ),
            ButtonSegment(value: TipoRegistro.memoria, label: Text('Memórias')),
          ],
          selected: {_tipo},
          onSelectionChanged: (tipos) => setState(() => _tipo = tipos.first),
        ),
        const SizedBox(height: 12),
        TextField(
          maxLength: 120,
          textInputAction: TextInputAction.search,
          decoration: const InputDecoration(
            labelText: 'Buscar nesta realidade',
          ),
          onSubmitted: (valor) => setState(() => _busca = valor.trim()),
        ),
        Text('${_selecionados.length} de $_limite registros selecionados'),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: CheckboxListTile(
                title: Text(item['titulo'] as String),
                value: _selecionados.containsKey((
                  _tipo,
                  item[_tipo.chave] as String,
                )),
                onChanged:
                    _selecionados.length < _limite ||
                        _selecionados.containsKey((
                          _tipo,
                          item[_tipo.chave] as String,
                        ))
                    ? (_) => _alternar(item)
                    : null,
              ),
            ),
        ],
      ),
    ),
    bottomNavigationBar: SafeArea(
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Wrap(
          alignment: WrapAlignment.center,
          spacing: 12,
          children: [
            TextButton(
              onPressed: _selecionados.isEmpty
                  ? null
                  : () => setState(_selecionados.clear),
              child: const Text('Limpar seleção'),
            ),
            FilledButton(
              onPressed: _selecionados.isEmpty ? null : _continuar,
              child: const Text('Revisar seleção'),
            ),
          ],
        ),
      ),
    ),
  );
}

class _RevisarLoteColecaoTela extends StatefulWidget {
  const _RevisarLoteColecaoTela({
    required this.api,
    required this.rota,
    required this.nome,
    required this.itens,
  });

  final ParallelMeApi api;
  final String rota;
  final String nome;
  final List<_EntradaLoteColecao> itens;

  @override
  State<_RevisarLoteColecaoTela> createState() =>
      _RevisarLoteColecaoTelaState();
}

class _RevisarLoteColecaoTelaState extends State<_RevisarLoteColecaoTela> {
  final _concluidos = <(TipoRegistro, String)>{};
  final _falhas = <(TipoRegistro, String), String>{};
  bool _ocupado = false;
  bool _tentou = false;

  Future<void> _salvar() async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _tentou = true;
      _falhas.clear();
    });
    for (final item in widget.itens) {
      final chave = (item.tipo, item.id);
      if (_concluidos.contains(chave)) continue;
      try {
        final id = Uri.encodeComponent(item.id);
        await widget.api.gravar(
          'PUT',
          '${widget.rota}/itens/${item.tipo.name}/$id',
          {'ordem': 0, 'preservarOrdem': true},
        );
        if (!mounted) return;
        setState(() => _concluidos.add(chave));
      } catch (erro) {
        if (!mounted) return;
        setState(() => _falhas[chave] = erroVisivel(erro));
      }
    }
    if (mounted) setState(() => _ocupado = false);
  }

  @override
  Widget build(BuildContext context) {
    final completo = _concluidos.length == widget.itens.length;
    return PopScope<bool>(
      canPop: !_ocupado && _concluidos.isEmpty,
      child: Scaffold(
        appBar: AppBar(title: const Text('Revisar inclusão de registros')),
        body: ColunaCentral(
          largura: 740,
          children: [
            Text(widget.nome, style: Theme.of(context).textTheme.headlineSmall),
            const SizedBox(height: 12),
            if (_tentou)
              Text(
                '${_concluidos.length} de ${widget.itens.length} registros na coleção',
              ),
            if (_ocupado) const LinearProgressIndicator(),
            for (final item in widget.itens)
              Card(
                child: ListTile(
                  title: Text(item.titulo),
                  leading: Icon(
                    _concluidos.contains((item.tipo, item.id))
                        ? Icons.check_circle_outline
                        : item.tipo.icone,
                  ),
                  subtitle: Text(
                    _falhas[(item.tipo, item.id)] ?? item.tipo.nome,
                  ),
                ),
              ),
            const SizedBox(height: 12),
            Wrap(
              spacing: 10,
              children: [
                if (!completo)
                  FilledButton(
                    onPressed: _ocupado ? null : _salvar,
                    child: Text(
                      _tentou
                          ? 'Tentar novamente os pendentes'
                          : 'Adicionar à coleção',
                    ),
                  ),
                TextButton(
                  onPressed: _ocupado
                      ? null
                      : () => Navigator.pop(context, _concluidos.isNotEmpty),
                  child: Text(_concluidos.isEmpty ? 'Voltar' : 'Concluir'),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
