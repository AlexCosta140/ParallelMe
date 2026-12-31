part of 'registros_vida.dart';

class _AdicionarItemColecao extends StatefulWidget {
  const _AdicionarItemColecao({
    required this.biblioteca,
    required this.rota,
    required this.tipo,
  });

  final ColecoesRegistrosTela biblioteca;
  final String rota;
  final TipoRegistro tipo;

  @override
  State<_AdicionarItemColecao> createState() => _AdicionarItemColecaoState();
}

class _AdicionarItemColecaoState extends State<_AdicionarItemColecao> {
  String _busca = '';
  bool _ocupado = false;
  String? _erro;

  Future<void> _adicionar(Dados item) async {
    if (_ocupado) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar inclusão em coleção',
      item: item['titulo'] as String,
      efeito: 'O registro será incluído nesta coleção privada.',
      confirmar: 'Adicionar à coleção',
      icone: Icons.playlist_add_rounded,
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final id = Uri.encodeComponent(item[widget.tipo.chave] as String);
      await widget.biblioteca.api.gravar(
        'PUT',
        '${widget.rota}/itens/${widget.tipo.name}/$id',
        {'ordem': 0, 'preservarOrdem': true},
      );
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(
        title: Text('Adicionar ${widget.tipo.nome.toLowerCase()}'),
      ),
      body: ListaPaginada(
        api: widget.biblioteca.api,
        rota: Uri(
          path: '${widget.biblioteca.rotaVida}/${widget.tipo.rota}',
          queryParameters: {if (_busca.isNotEmpty) 'busca': _busca},
        ).toString(),
        tamanhoPagina: 20,
        vazia: 'Nenhum registro encontrado.',
        cabecalho: [
          TextField(
            enabled: !_ocupado,
            maxLength: 120,
            textInputAction: TextInputAction.search,
            onSubmitted: (valor) => setState(() {
              _busca = valor.trim();
              _erro = null;
            }),
            decoration: const InputDecoration(
              labelText: 'Buscar registros',
              helperText: 'Pressione Enter ou Buscar para aplicar.',
            ),
          ),
          if (_ocupado) const LinearProgressIndicator(),
          if (_erro case final String erro) Aviso(erro, erro: true),
        ],
        montar: (itens) => Column(
          children: [
            for (final item in itens)
              Card(
                child: ListTile(
                  leading: Icon(widget.tipo.icone, color: ciano),
                  title: Text(item['titulo'] as String),
                  subtitle: Text(
                    item['conteudo'] as String,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                  ),
                  trailing: const Icon(Icons.add_rounded),
                  onTap: _ocupado ? null : () => _adicionar(item),
                ),
              ),
          ],
        ),
      ),
    ),
  );
}

class _ItemColecaoTela extends StatefulWidget {
  const _ItemColecaoTela({
    required this.biblioteca,
    required this.tipo,
    required this.rota,
    required this.conteudoId,
  });

  final ColecoesRegistrosTela biblioteca;
  final TipoRegistro tipo;
  final String rota;
  final String conteudoId;

  @override
  State<_ItemColecaoTela> createState() => _ItemColecaoTelaState();
}

class _ItemColecaoTelaState extends State<_ItemColecaoTela> {
  ParallelMeApi get _api => widget.biblioteca.api;
  late Future<Dados> _dados = _api.obter(widget.rota);
  bool _ocupado = false;
  String? _erro;

  void _atualizar() => setState(() => _dados = _api.obter(widget.rota));

  Future<void> _abrirRegistro() async {
    await _abrirRegistroTela<bool>(
      context,
      RegistroTela(
        api: _api,
        tipo: widget.tipo,
        rota:
            '${widget.biblioteca.rotaVida}/${widget.tipo.rota}/${widget.conteudoId}',
        edita: widget.biblioteca.edita,
        usuarioId: widget.biblioteca.usuario,
        categorias: lista(
          widget.biblioteca.inicio[widget.tipo.categoriasIniciais] ?? [],
        ),
      ),
    );
    if (mounted) _atualizar();
  }

  Future<void> _editarOrdem(Dados item) async {
    await _abrirRegistroTela<bool>(
      context,
      _EditarOrdemColecao(
        api: _api,
        rota: widget.rota,
        titulo: item['titulo'] as String,
        atual: item['ordem'] as int,
      ),
    );
    if (mounted) _atualizar();
  }

  Future<void> _remover(Dados item) async {
    if (_ocupado ||
        !await revisarAcao(
          context,
          titulo: 'Remover da coleção',
          item: item['titulo'] as String,
          efeito: 'O vínculo será removido desta coleção. '
              'O registro permanece disponível na realidade.',
          confirmar: 'Remover da coleção',
          icone: Icons.bookmark_remove_outlined,
          dados: [
            ('Tipo de registro', widget.tipo.nome),
            if (item['adicionadoEm'] case final String data)
              ('Adicionado à coleção', horarioFormatado(context, data)),
          ],
        ) ||
        !mounted ||
        _ocupado)
      return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await _api.excluir(widget.rota);
      if (mounted) Navigator.of(context).pop();
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Item da coleção')),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (item) => ColunaCentral(
        largura: 700,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  item['titulo'] as String,
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                Text(widget.tipo.nome),
                Text('Ordem ${item['ordem']}'),
                if (item['adicionadoEm'] case final String data)
                  Text('Adicionado em ${horarioFormatado(context, data)}'),
                Wrap(
                  spacing: 8,
                  children: [
                    TextButton(
                      onPressed: _ocupado ? null : _abrirRegistro,
                      child: const Text('Abrir registro'),
                    ),
                    TextButton(
                      onPressed: _ocupado ? null : () => _editarOrdem(item),
                      child: const Text('Editar ordem'),
                    ),
                    TextButton(
                      onPressed: _ocupado ? null : () => _remover(item),
                      child: const Text('Remover da coleção'),
                    ),
                  ],
                ),
              ],
            ),
          ),
          if (_ocupado) const LinearProgressIndicator(),
          if (_erro case final String erro) Aviso(erro, erro: true),
        ],
      ),
    ),
  );
}

class _EditarOrdemColecao extends StatefulWidget {
  const _EditarOrdemColecao({
    required this.api,
    required this.rota,
    required this.titulo,
    required this.atual,
  });
  final ParallelMeApi api;
  final String rota;
  final String titulo;
  final int atual;

  @override
  State<_EditarOrdemColecao> createState() => _EditarOrdemColecaoState();
}

class _EditarOrdemColecaoState extends State<_EditarOrdemColecao> {
  final _form = GlobalKey<FormState>();
  late final _ordem = TextEditingController(text: '${widget.atual}');
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _ordem.dispose();
    super.dispose();
  }

  Future<void> _salvar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final ordem = int.parse(_ordem.text.trim());
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar posição na coleção',
      item: 'Item selecionado',
      efeito: 'A posição altera a ordem de exibição dentro desta coleção.',
      confirmar: 'Aplicar posição',
      icone: Icons.sort_rounded,
      dados: [
        ('Posição atual', widget.atual.toString()),
        ('Nova posição', ordem.toString()),
      ],
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('PUT', widget.rota, {
        'ordem': ordem,
        'ordemEsperada': widget.atual,
      });
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        setState(() {
          _erro = erro is ApiFalha && erro.status == 409
              ? 'O item foi alterado ou removido. Volte ao detalhe para consultar a situação.'
              : erroVisivel(erro);
        });
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Editar ordem na coleção')),
      body: Form(
        key: _form,
        child: ColunaCentral(
          largura: 680,
          children: [
            Text(widget.titulo, style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 12),
            TextFormField(
              controller: _ordem,
              enabled: !_ocupado,
              keyboardType: TextInputType.number,
              decoration: const InputDecoration(
                labelText: 'Ordem',
                helperText: 'Itens com números menores aparecem primeiro.',
              ),
              validator: (texto) {
                final ordem = int.tryParse(texto?.trim() ?? '');
                return ordem == null || ordem < 0 || ordem > 10000
                    ? 'Informe um número inteiro de 0 a 10.000.'
                    : null;
              },
            ),
            const SizedBox(height: 12),
            if (_erro case final String erro) Aviso(erro, erro: true),
            AcaoPrincipal('Salvar ordem', ocupado: _ocupado, acao: _salvar),
          ],
        ),
      ),
    ),
  );
}
