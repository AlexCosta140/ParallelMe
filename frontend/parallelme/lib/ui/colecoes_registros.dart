part of 'registros_vida.dart';

Future<T?> _abrirRegistroTela<T>(BuildContext context, Widget tela) =>
    Navigator.of(context).push<T>(MaterialPageRoute(builder: (_) => tela));

class ColecoesRegistrosTela extends StatefulWidget {
  const ColecoesRegistrosTela({
    super.key,
    required this.api,
    required this.rotaVida,
    required this.usuario,
    required this.edita,
    required this.inicio,
    this.filtroNome,
  });
  final ParallelMeApi api;
  final String rotaVida;
  final String usuario;
  final bool edita;
  final Dados inicio;
  final String? filtroNome;

  @override
  State<ColecoesRegistrosTela> createState() => _ColecoesRegistrosState();
}

class _ColecoesRegistrosState extends State<ColecoesRegistrosTela> {
  int _versao = 0;
  String get _rota => '${widget.rotaVida}/colecoes';

  Future<void> _abrir(Dados? item) async {
    await _abrirRegistroTela<void>(
      context,
      item == null
          ? _EditarColecao(api: widget.api, rota: _rota)
          : _DetalheColecao(
              biblioteca: widget,
              rota: "$_rota/${item['colecaoId']}",
            ),
    );
    if (mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Coleções privadas')),
    body: ListaPaginada(
      api: widget.api,
      rota: widget.filtroNome == null
          ? _rota
          : Uri(path: _rota, queryParameters: {'nome': widget.filtroNome!}).toString(),
      versao: _versao,
      vazia: 'Nenhuma coleção criada.',
      cabecalho: [
        TextButton.icon(
          onPressed: () => _abrir(null),
          icon: const Icon(Icons.add),
          label: const Text('Nova coleção'),
        ),
      ],
      montar: (itens) => _listaColecoes(itens, _abrir),
    ),
  );
}

Widget _listaColecoes(List<Dados> itens, ValueChanged<Dados> abrir) => Column(
  children: [
    for (final item in itens)
      Card(
        child: ListTile(
          leading: const Icon(
            Icons.collections_bookmark_outlined,
            color: ciano,
          ),
          title: Text(item['nome'] as String),
          subtitle: item['descricao'] is String
              ? Text(item['descricao'] as String)
              : null,
          trailing: const Icon(Icons.chevron_right_rounded),
          onTap: () => abrir(item),
        ),
      ),
  ],
);

class _DetalheColecao extends StatefulWidget {
  const _DetalheColecao({required this.biblioteca, required this.rota});
  final ColecoesRegistrosTela biblioteca;
  final String rota;

  @override
  State<_DetalheColecao> createState() => _DetalheColecaoState();
}

class _DetalheColecaoState extends State<_DetalheColecao> {
  ParallelMeApi get _api => widget.biblioteca.api;
  late Future<Dados> _dados = _api.obter(widget.rota);
  int _versao = 0;
  bool _ocupado = false;

  void _atualizar() => setState(() {
    _dados = _api.obter(widget.rota);
    _versao++;
  });

  Future<void> _excluir(Dados dados) async {
    if (_ocupado ||
        !await revisarAcao(
          context,
          titulo: 'Excluir coleção',
          item: dados['nome'] as String,
          efeito: 'A coleção e seus vínculos serão removidos. '
              'As histórias e memórias permanecem na realidade.',
          confirmar: 'Excluir coleção',
          icone: Icons.collections_bookmark_outlined,
          dados: [
            if (dados['descricao'] case final String texto when texto.trim().isNotEmpty)
              ('Descrição', texto),
            if (dados['alteradaEm'] case final String data)
              ('Última alteração', horarioFormatado(context, data)),
          ],
        ) ||
        !mounted ||
        _ocupado)
      return;
    setState(() => _ocupado = true);
    try {
      await _api.excluir(widget.rota, versao: dados['versao'] as String);
      if (mounted) Navigator.of(context).pop();
    } catch (erro) {
      if (mounted)
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text(erroVisivel(erro))));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _adicionar(TipoRegistro tipo) async {
    final mudou = await _abrirRegistroTela<bool>(
      context,
      _AdicionarItemColecao(biblioteca: widget.biblioteca, rota: widget.rota, tipo: tipo),
    );
    if (mounted && mudou == true) setState(() => _versao++);
  }

  Future<void> _item(Dados item) async {
    final tipo = item['tipo'] == 'historia' ? TipoRegistro.historia : TipoRegistro.memoria;
    final id = Uri.encodeComponent(item['conteudoId'] as String);
    await _abrirRegistroTela<void>(
      context,
      _ItemColecaoTela(
        biblioteca: widget.biblioteca,
        tipo: tipo,
        rota: '${widget.rota}/itens/${tipo.name}/$id',
        conteudoId: id,
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Detalhe da coleção')),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) => ListaPaginada(
        api: _api,
        rota: '${widget.rota}/itens',
        versao: _versao,
        vazia: 'Nenhum registro nesta coleção.',
        cabecalho: [
          Text(
            dados['nome'] as String,
            style: Theme.of(context).textTheme.headlineSmall,
          ),
          if (dados['descricao'] case final String descricao) Text(descricao),
          Wrap(
            spacing: 8,
            children: [
              OutlinedButton.icon(
                onPressed: _ocupado ? null : () => _abrirRegistroTela<void>(
                  context,
                  _LerColecaoTela(
                    biblioteca: widget.biblioteca,
                    rota: widget.rota,
                    nome: dados['nome'] as String,
                  ),
                ),
                icon: const Icon(Icons.menu_book_outlined),
                label: const Text('Ler coleção'),
              ),
              OutlinedButton.icon(
                onPressed: _ocupado ? null : () => _adicionar(TipoRegistro.historia),
                icon: const Icon(Icons.add_rounded),
                label: const Text('Adicionar história'),
              ),
              OutlinedButton.icon(
                onPressed: _ocupado ? null : () => _adicionar(TipoRegistro.memoria),
                icon: const Icon(Icons.add_rounded),
                label: const Text('Adicionar memória'),
              ),
              OutlinedButton.icon(
                onPressed: _ocupado ? null : () async {
                  final mudou = await _abrirRegistroTela<bool>(
                    context,
                    _SelecionarLoteColecaoTela(
                      biblioteca: widget.biblioteca,
                      rotaColecao: widget.rota,
                      nome: dados['nome'] as String,
                    ),
                  );
                  if (mudou == true && mounted) _atualizar();
                },
                icon: const Icon(Icons.playlist_add_rounded),
                label: const Text('Adicionar vários registros'),
              ),
              TextButton(
                onPressed: _ocupado
                    ? null
                    : () async {
                        final mudou = await _abrirRegistroTela<bool>(
                          context,
                          _EditarColecao(
                            api: _api,
                            rota: widget.rota,
                            item: dados,
                          ),
                        );
                        if (mounted && mudou == true) _atualizar();
                      },
                child: const Text('Editar coleção'),
              ),
              TextButton(
                onPressed: _ocupado ? null : () => _excluir(dados),
                child: const Text('Excluir coleção'),
              ),
            ],
          ),
        ],
        montar: (itens) => Column(
          children: [
            for (final item in itens)
              Card(
                child: ListTile(
                  title: Text(item['titulo'] as String),
                  subtitle: Text(
                    "${item['tipo'] == 'historia' ? 'História' : 'Memória'} · Ordem ${item['ordem']}",
                  ),
                  onTap: _ocupado ? null : () => _item(item),
                  trailing: const Icon(Icons.chevron_right_rounded),
                ),
              ),
          ],
        ),
      ),
    ),
  );
}

class _EditarColecao extends StatefulWidget {
  const _EditarColecao({required this.api, required this.rota, this.item});
  final ParallelMeApi api;
  final String rota;
  final Dados? item;

  @override
  State<_EditarColecao> createState() => _EditarColecaoState();
}

class _EditarColecaoState extends State<_EditarColecao> {
  final _form = GlobalKey<FormState>();
  late final _nome = TextEditingController(
    text: widget.item?['nome'] as String?,
  );
  late final _descricao = TextEditingController(
    text: widget.item?['descricao'] as String?,
  );
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _nome.dispose();
    _descricao.dispose();
    super.dispose();
  }

  Future<void> _salvar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar dados da coleção',
      item: _nome.text.trim(),
      efeito: 'A coleção será identificada por este nome na sua biblioteca privada.',
      confirmar: 'Salvar coleção',
      icone: Icons.collections_bookmark_outlined,
      dados: [
        if (_descricao.text.trim().isNotEmpty)
          ('Descrição', _descricao.text.trim()),
      ],
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final item = widget.item;
      await widget.api.gravar(item == null ? 'POST' : 'PUT', widget.rota, {
        'nome': _nome.text.trim(),
        'descricao': _descricao.text.trim(),
        if (item != null) 'versao': item['versao'],
      });
      if (mounted && item == null) {
        await mostrarFinalizacaoFluxo(
          context,
          titulo: 'Coleção privada criada',
          resumo: 'Abra a coleção para adicionar histórias e memórias desta realidade.',
          voltar: 'Voltar às coleções',
          detalhes: [('Coleção', _nome.text.trim())],
        );
      }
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
        title: Text(
          widget.item == null
              ? 'Nova coleção privada'
              : 'Editar coleção privada',
        ),
      ),
      body: ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Form(
              key: _form,
              child: Column(
                children: [
                  TextFormField(
                    controller: _nome,
                    enabled: !_ocupado,
                    maxLength: 120,
                    decoration: const InputDecoration(labelText: 'Nome'),
                    validator: (texto) => texto?.trim().isNotEmpty == true
                        ? null
                        : 'Informe o nome.',
                  ),
                  TextFormField(
                    controller: _descricao,
                    enabled: !_ocupado,
                    maxLength: 500,
                    maxLines: 3,
                    decoration: const InputDecoration(labelText: 'Descrição'),
                  ),
                  FilledButton(
                    onPressed: _ocupado ? null : _salvar,
                    child: const Text('Salvar coleção'),
                  ),
                ],
              ),
            ),
          ),
          if (_erro != null) Aviso(_erro!, erro: true),
        ],
      ),
    ),
  );
}

class _ColecoesDoRegistro extends StatefulWidget {
  const _ColecoesDoRegistro({
    required this.api,
    required this.rotaRegistro,
    required this.tipo,
  });
  final ParallelMeApi api;
  final String rotaRegistro;
  final TipoRegistro tipo;

  @override
  State<_ColecoesDoRegistro> createState() => _ColecoesDoRegistroState();
}

class _ColecoesDoRegistroState extends State<_ColecoesDoRegistro> {
  late final _segmentos = Uri.parse(widget.rotaRegistro).pathSegments;
  late final _vida = _segmentos.take(3).join('/');
  late final _alvo =
      "${widget.tipo == TipoRegistro.historia ? 'historia' : 'memoria'}/${_segmentos.last}";
  int _versao = 0;
  bool _ocupado = false;
  String? _erro;

  Future<void> _alterar(Dados item, {required bool incluir}) async {
    if (_ocupado) return;
    final confirmou = await revisarAcao(
      context,
      titulo: incluir
          ? 'Revisar inclusão na coleção'
          : 'Revisar retirada da coleção',
      item: item['nome'] as String,
      efeito: incluir ? 'O registro passará a aparecer nesta coleção privada.' : 'O vínculo com esta coleção será retirado. O registro continuará na sua realidade.',
      confirmar: incluir ? 'Adicionar registro' : 'Retirar registro',
      icone: Icons.bookmarks_outlined,
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final rota = "$_vida/colecoes/${item['colecaoId']}/itens/$_alvo";
      if (incluir) {
        await widget.api.gravar('PUT', rota, {
          'ordem': 0,
          'preservarOrdem': true,
        });
      } else {
        await widget.api.excluir(rota);
      }
      if (mounted) setState(() => _versao++);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Coleções deste registro')),
    body: ListaPaginada(
      api: widget.api,
      rota: '$_vida/conteudos/$_alvo/colecoes',
      versao: _versao,
      vazia: 'Este registro ainda está fora das suas coleções.',
      cabecalho: [
        TextButton.icon(
          onPressed: _ocupado
              ? null
              : () async {
                  final item = await _abrirRegistroTela<Dados>(
                    context,
                    _EscolherColecao(api: widget.api, rota: '$_vida/colecoes'),
                  );
                  if (mounted && item != null)
                    await _alterar(item, incluir: true);
                },
          icon: const Icon(Icons.add),
          label: const Text('Adicionar a uma coleção'),
        ),
        if (_ocupado) const LinearProgressIndicator(),
        if (_erro != null) Aviso(_erro!, erro: true),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                title: Text(item['nome'] as String),
                trailing: IconButton(
                  tooltip: 'Remover desta coleção',
                  icon: const Icon(Icons.remove_circle_outline),
                  onPressed: _ocupado
                      ? null
                      : () => _alterar(item, incluir: false),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}

class _EscolherColecao extends StatelessWidget {
  const _EscolherColecao({required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Escolher coleção')),
    body: ListaPaginada(
      api: api,
      rota: rota,
      vazia: 'Crie uma coleção em Coleções privadas.',
      montar: (itens) =>
          _listaColecoes(itens, (item) => Navigator.of(context).pop(item)),
    ),
  );
}
