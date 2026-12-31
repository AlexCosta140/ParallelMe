part of 'registros_vida.dart';

typedef _ConsultaColecoes = ({Dados vida, List<Dados>? itens});
typedef _ColecaoNoMultiverso = ({Dados vida, Dados item});

class BibliotecaMultiversoTela extends StatelessWidget {
  const BibliotecaMultiversoTela({
    super.key,
    required this.api,
    required this.vidas,
    required this.usuario,
  });

  final ParallelMeApi api;
  final List<Dados> vidas;
  final String usuario;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Biblioteca privada')),
    body: ColunaCentral(
      largura: 760,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(
                Icons.collections_bookmark_outlined,
                color: ciano,
                size: 36,
              ),
              const SizedBox(height: 10),
              Text(
                'Suas histórias e memórias salvas',
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              const SizedBox(height: 8),
              const Text(
                'Reencontre suas coleções nas realidades ativas às quais você tem acesso.',
              ),
            ],
          ),
        ),
        const SizedBox(height: 16),
        if (vidas.isEmpty)
          const Aviso('Nenhuma realidade ativa está disponível.'),
        if (vidas.isNotEmpty)
          for (final (titulo, icone, tela) in <(String, IconData, Widget)>[
            (
              'Explorar por realidade',
              Icons.public_rounded,
              _RealidadesDaBibliotecaTela(biblioteca: this),
            ),
            (
              'Buscar coleções',
              Icons.search_rounded,
              _BuscarColecoesTela(biblioteca: this),
            ),
            (
              'Coleções alteradas recentemente',
              Icons.history_rounded,
              _ConsultaBibliotecaTela(biblioteca: this),
            ),
          ])
            Card(
              child: ListTile(
                leading: Icon(icone, color: ciano),
                title: Text(titulo),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrirRegistroTela<void>(context, tela),
              ),
            ),
      ],
    ),
  );
}

String _rotaColecaoVida(Dados vida) =>
    "api/vidas/${Uri.encodeComponent(vida['vidaId'] as String)}";

Future<ColecoesRegistrosTela> _prepararBibliotecaLocal(
  BibliotecaMultiversoTela biblioteca,
  Dados vida, {
  String? nome,
}) async {
  final rota = _rotaColecaoVida(vida);
  final inicio = await biblioteca.api.obter('$rota/inicio');
  final atual = objeto(inicio['vida']);
  return ColecoesRegistrosTela(
    api: biblioteca.api,
    rotaVida: rota,
    usuario: biblioteca.usuario,
    edita:
        atual['statusVida'] == 1 &&
        (atual['meuPapel'] == 1 || atual['meuPapel'] == 2),
    inicio: inicio,
    filtroNome: nome,
  );
}

class _RealidadesDaBibliotecaTela extends StatefulWidget {
  const _RealidadesDaBibliotecaTela({required this.biblioteca});
  final BibliotecaMultiversoTela biblioteca;

  @override
  State<_RealidadesDaBibliotecaTela> createState() =>
      _RealidadesDaBibliotecaTelaState();
}

class _RealidadesDaBibliotecaTelaState
    extends State<_RealidadesDaBibliotecaTela> {
  bool _abrindo = false;
  String? _erro;

  Future<void> _abrir(Dados vida) async {
    if (_abrindo) return;
    setState(() {
      _abrindo = true;
      _erro = null;
    });
    try {
      final tela = await _prepararBibliotecaLocal(widget.biblioteca, vida);
      if (mounted) await _abrirRegistroTela<void>(context, tela);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Coleções por realidade')),
    body: ColunaCentral(
      largura: 720,
      children: [
        if (_erro case final String erro) Aviso(erro, erro: true),
        if (_abrindo) const LinearProgressIndicator(),
        for (final vida in widget.biblioteca.vidas)
          Card(
            child: ListTile(
              leading: const Icon(Icons.public_rounded, color: ciano),
              title: Text(vida['nome'] as String),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: _abrindo ? null : () => _abrir(vida),
            ),
          ),
      ],
    ),
  );
}

class _BuscarColecoesTela extends StatefulWidget {
  const _BuscarColecoesTela({required this.biblioteca});
  final BibliotecaMultiversoTela biblioteca;

  @override
  State<_BuscarColecoesTela> createState() => _BuscarColecoesTelaState();
}

class _BuscarColecoesTelaState extends State<_BuscarColecoesTela> {
  final _form = GlobalKey<FormState>();
  final _nome = TextEditingController();

  @override
  void dispose() {
    _nome.dispose();
    super.dispose();
  }

  void _buscar() {
    if (!_form.currentState!.validate()) return;
    FocusScope.of(context).unfocus();
    _abrirRegistroTela<void>(
      context,
      _ConsultaBibliotecaTela(
        biblioteca: widget.biblioteca,
        nome: _nome.text.trim(),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Buscar coleções')),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 700,
        children: [
          TextFormField(
            controller: _nome,
            decoration: const InputDecoration(
              labelText: 'Nome ou parte do nome',
            ),
            maxLength: 120,
            textInputAction: TextInputAction.search,
            onFieldSubmitted: (_) => _buscar(),
            validator: (valor) {
              final tamanho = valor?.trim().length ?? 0;
              if (tamanho == 0) return 'Informe o nome da coleção.';
              return tamanho > 120 ? 'Use até 120 caracteres.' : null;
            },
          ),
          const SizedBox(height: 14),
          AcaoPrincipal('Buscar', ocupado: false, acao: _buscar),
        ],
      ),
    ),
  );
}

class _ConsultaBibliotecaTela extends StatefulWidget {
  const _ConsultaBibliotecaTela({required this.biblioteca, this.nome});
  final BibliotecaMultiversoTela biblioteca;
  final String? nome;

  @override
  State<_ConsultaBibliotecaTela> createState() =>
      _ConsultaBibliotecaTelaState();
}

class _ConsultaBibliotecaTelaState extends State<_ConsultaBibliotecaTela> {
  late Future<List<_ConsultaColecoes>> _dados = _buscar();
  bool _abrindo = false;
  String? _erro;
  bool get _recentes => widget.nome == null;

  Future<List<_ConsultaColecoes>> _buscar() async {
    final vidas = widget.biblioteca.vidas;
    final resultado = <_ConsultaColecoes>[];
    const simultaneas = 4;
    for (var i = 0; i < vidas.length && mounted; i += simultaneas) {
      resultado.addAll(
        await Future.wait(
          vidas.skip(i).take(simultaneas).map((vida) async {
            final rota = Uri(
              path: '${_rotaColecaoVida(vida)}/colecoes',
              queryParameters: {
                'pagina': '1',
                if (_recentes) 'recentes': 'true',
                if (widget.nome case final String nome) 'nome': nome,
              },
            );
            try {
              return (
                vida: vida,
                itens: await widget.biblioteca.api.listar(rota.toString()),
              );
            } on Exception {
              return (vida: vida, itens: null);
            }
          }),
        ),
      );
    }
    return resultado;
  }

  void _atualizar() => setState(() {
    _erro = null;
    _dados = _buscar();
  });

  Future<void> _abrir(Dados vida, [Dados? colecao]) async {
    if (_abrindo) return;
    setState(() {
      _abrindo = true;
      _erro = null;
    });
    try {
      final tela = await _prepararBibliotecaLocal(
        widget.biblioteca,
        vida,
        nome: widget.nome,
      );
      if (!mounted) return;
      final id = colecao?['colecaoId'] as String?;
      await _abrirRegistroTela<void>(
        context,
        id == null
            ? tela
            : _DetalheColecao(
                biblioteca: tela,
                rota: '${tela.rotaVida}/colecoes/${Uri.encodeComponent(id)}',
              ),
      );
      if (mounted) _atualizar();
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = false);
    }
  }

  List<_ColecaoNoMultiverso> _ordenar(List<_ConsultaColecoes> dados) {
    final colecoes = <_ColecaoNoMultiverso>[
      for (final grupo in dados)
        for (final item in grupo.itens ?? <Dados>[])
          (vida: grupo.vida, item: item),
    ];
    colecoes.sort((a, b) {
      final data = DateTime.parse(b.item['alteradaEm'] as String)
          .compareTo(DateTime.parse(a.item['alteradaEm'] as String));
      return data == 0
          ? (a.item['colecaoId'] as String).compareTo(
              b.item['colecaoId'] as String,
            )
          : data;
    });
    return colecoes.take(20).toList();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(_recentes ? 'Coleções recentes' : 'Resultados da biblioteca'),
      actions: [
        IconButton(
          onPressed: _abrindo ? null : _atualizar,
          tooltip: 'Atualizar',
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final falhas = dados.where((grupo) => grupo.itens == null);
        final encontrados = dados.where(
          (grupo) => grupo.itens?.isNotEmpty == true,
        );
        return ColunaCentral(
          largura: 800,
          children: [
            if (widget.nome case final String nome)
              Text(
                'Resultados para “$nome”',
                style: Theme.of(context).textTheme.headlineSmall,
              ),
            if (_erro case final String erro) Aviso(erro, erro: true),
            if (_abrindo) const LinearProgressIndicator(),
            if (falhas.isNotEmpty)
              const Aviso(
                'Algumas realidades estão indisponíveis. Atualize para tentar novamente.',
              ),
            if (falhas.isEmpty && encontrados.isEmpty)
              const Aviso('Nenhuma coleção encontrada nas realidades ativas.'),
            if (_recentes)
              for (final resultado in _ordenar(dados))
                Card(
                  child: ListTile(
                    leading: const Icon(
                      Icons.collections_bookmark_outlined,
                      color: ciano,
                    ),
                    title: Text(resultado.item['nome'] as String),
                    subtitle: Text(
                      "${resultado.vida['nome']} · ${horarioFormatado(context, resultado.item['alteradaEm'] as String)}",
                    ),
                    trailing: const Icon(Icons.chevron_right_rounded),
                    onTap: _abrindo
                        ? null
                        : () => _abrir(resultado.vida, resultado.item),
                  ),
                )
            else
              for (final grupo in encontrados)
                Card(
                  child: ListTile(
                    leading: const Icon(Icons.public_rounded, color: ciano),
                    title: Text(grupo.vida['nome'] as String),
                    subtitle: const Text('Ver coleções encontradas'),
                    trailing: const Icon(Icons.chevron_right_rounded),
                    onTap: _abrindo ? null : () => _abrir(grupo.vida),
                  ),
                ),
            for (final grupo in falhas)
              ListTile(
                leading: const Icon(Icons.cloud_off_outlined),
                title: Text(grupo.vida['nome'] as String),
                subtitle: const Text('Consulta indisponível'),
              ),
          ],
        );
      },
    ),
  );
}

class _LerColecaoTela extends StatefulWidget {
  const _LerColecaoTela({
    required this.biblioteca,
    required this.rota,
    required this.nome,
  });
  final ColecoesRegistrosTela biblioteca;
  final String rota;
  final String nome;

  @override
  State<_LerColecaoTela> createState() => _LerColecaoTelaState();
}

class _LerColecaoTelaState extends State<_LerColecaoTela> {
  TipoRegistro? _tipo;
  bool _abrindo = false;
  String? _erro;

  Future<void> _ler(Dados item) async {
    if (_abrindo) return;
    setState(() {
      _abrindo = true;
      _erro = null;
    });
    try {
      final tipo = item['tipo'] == 'historia'
          ? TipoRegistro.historia
          : TipoRegistro.memoria;
      final id = Uri.encodeComponent(item['conteudoId'] as String);
      final registro = await widget.biblioteca.api.obter(
        '${widget.biblioteca.rotaVida}/${tipo.rota}/$id',
      );
      if (mounted) {
        await _abrirRegistroTela<void>(
          context,
          _LeituraRegistroTela(tipo: tipo, item: registro),
        );
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Leitura da coleção')),
    body: ListaPaginada(
      api: widget.biblioteca.api,
      rota: Uri(
        path: '${widget.rota}/itens',
        queryParameters: {
          if (_tipo case final TipoRegistro tipo) 'tipo': tipo.name,
        },
      ).toString(),
      vazia: 'Nenhum registro disponível com este filtro.',
      cabecalho: [
        Text(widget.nome, style: Theme.of(context).textTheme.headlineSmall),
        const SizedBox(height: 12),
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            for (final tipo in <TipoRegistro?>[null, ...TipoRegistro.values])
              ChoiceChip(
                label: Text(switch (tipo) {
                  TipoRegistro.historia => 'Histórias',
                  TipoRegistro.memoria => 'Memórias',
                  null => 'Todos',
                }),
                selected: _tipo == tipo,
                onSelected: _abrindo
                    ? null
                    : (_) => setState(() {
                        _tipo = tipo;
                        _erro = null;
                      }),
              ),
          ],
        ),
        if (_erro case final String erro) Aviso(erro, erro: true),
        if (_abrindo) const LinearProgressIndicator(),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                title: Text(item['titulo'] as String),
                leading: const Icon(Icons.menu_book_outlined, color: ciano),
                subtitle: Text(
                  item['tipo'] == 'historia' ? 'História' : 'Memória',
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: _abrindo ? null : () => _ler(item),
              ),
            ),
        ],
      ),
    ),
  );
}
