part of 'arquivos_realidade.dart';

enum _CategoriaAcervo {
  todas('Todos os formatos', Icons.attach_file_rounded),
  imagem('Imagens', Icons.image_outlined),
  audio('Áudios', Icons.headphones_outlined),
  video('Vídeos', Icons.movie_outlined),
  pdf('PDFs', Icons.picture_as_pdf_outlined);

  const _CategoriaAcervo(this.rotulo, this.icone);
  final String rotulo;
  final IconData icone;
}

typedef _FiltroAcervo = ({
  String nome,
  _CategoriaAcervo categoria,
  DateTimeRange? periodo,
});
typedef _ArquivosNoAcervo = ({Dados vida, List<Dados>? arquivos});
typedef _ArquivoNoAcervo = ({Dados vida, Dados arquivo});

const _FiltroAcervo _semFiltroAcervo = (
  nome: '',
  categoria: _CategoriaAcervo.todas,
  periodo: null,
);
const _limiteRecentes = 20;

String _rotaVidaAcervo(Dados vida) =>
    "api/vidas/${Uri.encodeComponent(vida['vidaId'] as String)}";

Future<void> _abrirAcervo(BuildContext context, Widget tela) =>
    Navigator.of(context).push<void>(MaterialPageRoute(builder: (_) => tela));

class AcervoMultiversoTela extends StatelessWidget {
  const AcervoMultiversoTela({
    super.key,
    required this.api,
    required this.vidas,
  });
  final ParallelMeApi api;
  final List<Dados> vidas;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Acervo do Multiverso')),
    body: ColunaCentral(
      largura: 760,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(
                Icons.collections_bookmark_outlined,
                size: 36,
                color: ciano,
              ),
              const SizedBox(height: 12),
              Text(
                'Arquivos das suas histórias',
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              const SizedBox(height: 8),
              const Text(
                'Encontre anexos e capas das histórias às quais você tem acesso.',
              ),
            ],
          ),
        ),
        const SizedBox(height: 16),
        for (final (titulo, icone, tela) in <(String, IconData, Widget)>[
          if (vidas.any(_podeAnexarNoAcervo))
            (
              'Anexar arquivo a uma história',
              Icons.upload_file_outlined,
              _RealidadeParaAnexoTela(
                api: api,
                vidas: vidas.where(_podeAnexarNoAcervo).toList(),
              ),
            ),
          (
            'Arquivos recentes',
            Icons.history_rounded,
            _RecentesDoAcervoTela(api: api, vidas: vidas),
          ),
          (
            'Buscar arquivos',
            Icons.search,
            _BuscarNoAcervoTela(api: api, vidas: vidas),
          ),
          (
            'Explorar por realidade',
            Icons.public_rounded,
            _RealidadesDoAcervoTela(api: api, vidas: vidas),
          ),
        ])
          Card(
            child: ListTile(
              leading: Icon(icone, color: ciano),
              title: Text(titulo),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => _abrirAcervo(context, tela),
            ),
          ),
      ],
    ),
  );
}

class _RealidadesDoAcervoTela extends StatelessWidget {
  const _RealidadesDoAcervoTela({required this.api, required this.vidas});
  final ParallelMeApi api;
  final List<Dados> vidas;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Arquivos por realidade')),
    body: ColunaCentral(
      largura: 740,
      children: [
        if (vidas.isEmpty)
          const Aviso('Nenhuma realidade ativa está disponível.'),
        for (final vida in vidas)
          _cartaoRealidadeAcervo(
            context,
            api,
            vida,
            _semFiltroAcervo,
            subtitulo: vida['souProprietario'] == true
                ? 'Minha realidade'
                : 'Realidade compartilhada',
          ),
      ],
    ),
  );
}

class _BuscarNoAcervoTela extends StatefulWidget {
  const _BuscarNoAcervoTela({required this.api, required this.vidas});
  final ParallelMeApi api;
  final List<Dados> vidas;

  @override
  State<_BuscarNoAcervoTela> createState() => _BuscarNoAcervoTelaState();
}

class _BuscarNoAcervoTelaState extends State<_BuscarNoAcervoTela> {
  final _nome = TextEditingController();
  _CategoriaAcervo _categoria = _CategoriaAcervo.todas;
  DateTimeRange? _periodo;

  bool get _podeBuscar =>
      _nome.text.trim().isNotEmpty ||
      _categoria != _CategoriaAcervo.todas ||
      _periodo != null;

  Future<void> _filtrarPeriodo() async {
    FocusScope.of(context).unfocus();
    final periodo = await Navigator.of(context).push<DateTimeRange>(
      MaterialPageRoute(
        builder: (_) => _PeriodoArquivosTela(periodo: _periodo),
      ),
    );
    if (!mounted || periodo == null) return;
    setState(() => _periodo = periodo);
  }

  @override
  void dispose() {
    _nome.dispose();
    super.dispose();
  }

  void _buscar() {
    final nome = _nome.text.trim();
    if (!_podeBuscar) return;
    FocusScope.of(context).unfocus();
    _abrirAcervo(
      context,
      _ResultadosDoAcervoTela(
        api: widget.api,
        vidas: widget.vidas,
        filtro: (nome: nome, categoria: _categoria, periodo: _periodo),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Buscar arquivos')),
    body: ColunaCentral(
      largura: 700,
      children: [
        TextField(
          controller: _nome,
          decoration: const InputDecoration(labelText: 'Nome ou parte do nome'),
          maxLength: 120,
          textInputAction: TextInputAction.search,
          onChanged: (_) => setState(() {}),
          onSubmitted: (_) => _buscar(),
        ),
        const SizedBox(height: 12),
        DropdownButtonFormField<_CategoriaAcervo>(
          initialValue: _categoria,
          decoration: const InputDecoration(labelText: 'Formato'),
          isExpanded: true,
          items: [
            for (final categoria in _CategoriaAcervo.values)
              DropdownMenuItem(value: categoria, child: Text(categoria.rotulo)),
          ],
          onChanged: (categoria) =>
              setState(() => _categoria = categoria ?? _CategoriaAcervo.todas),
        ),
        const SizedBox(height: 12),
        Wrap(
          spacing: 8,
          runSpacing: 8,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            OutlinedButton.icon(
              onPressed: _filtrarPeriodo,
              icon: const Icon(Icons.date_range_outlined),
              label: const Text('Período de envio'),
            ),
            if (_periodo case final DateTimeRange periodo)
              InputChip(
                label: Text(_rotuloPeriodoArquivos(context, periodo)),
                deleteButtonTooltipMessage: 'Limpar filtro de data',
                onDeleted: () => setState(() => _periodo = null),
              ),
          ],
        ),
        const SizedBox(height: 18),
        AcaoPrincipal('Buscar', acao: _podeBuscar ? _buscar : null),
      ],
    ),
  );
}

Future<List<_ArquivosNoAcervo>> _consultarAcervo(
  ParallelMeApi api,
  List<Dados> vidas,
  _FiltroAcervo filtro,
  bool Function() ativo,
) async {
  final resultados = <_ArquivosNoAcervo>[];
  const simultaneas = 4;
  for (var i = 0; i < vidas.length && ativo(); i += simultaneas) {
    resultados.addAll(
      await Future.wait(
        vidas.skip(i).take(simultaneas).map((vida) async {
          final rota = Uri(
            path: '${_rotaVidaAcervo(vida)}/arquivos',
            queryParameters: {
              'pagina': '1',
              ..._parametrosPeriodoArquivos(filtro.periodo),
              if (filtro.nome.isNotEmpty) 'nome': filtro.nome,
              if (filtro.categoria != _CategoriaAcervo.todas)
                'categoria': filtro.categoria.name,
            },
          );
          try {
            return (vida: vida, arquivos: await api.listar(rota.toString()));
          } on Exception {
            return (vida: vida, arquivos: null);
          }
        }),
      ),
    );
  }
  return resultados;
}

Widget _cartaoRealidadeAcervo(
  BuildContext context,
  ParallelMeApi api,
  Dados vida,
  _FiltroAcervo filtro, {
  required String subtitulo,
}) => Card(
  child: ListTile(
    leading: const Icon(Icons.folder_outlined, color: ciano),
    title: Text(vida['nome'] as String),
    subtitle: Text(subtitulo),
    trailing: const Icon(Icons.chevron_right_rounded),
    onTap: () => _abrirAcervo(
      context,
      ArquivosRealidadeTela(
        api: api,
        rotaVida: _rotaVidaAcervo(vida),
        nome: filtro.nome.isEmpty ? null : filtro.nome,
        periodo: filtro.periodo,
        categoria: filtro.categoria == _CategoriaAcervo.todas
            ? null
            : filtro.categoria.name,
      ),
    ),
  ),
);

class _ResultadosDoAcervoTela extends StatefulWidget {
  const _ResultadosDoAcervoTela({
    required this.api,
    required this.vidas,
    required this.filtro,
  });
  final ParallelMeApi api;
  final List<Dados> vidas;
  final _FiltroAcervo filtro;

  @override
  State<_ResultadosDoAcervoTela> createState() =>
      _ResultadosDoAcervoTelaState();
}

class _ResultadosDoAcervoTelaState extends State<_ResultadosDoAcervoTela> {
  late Future<List<_ArquivosNoAcervo>> _dados = _buscar();

  Future<List<_ArquivosNoAcervo>> _buscar() =>
      _consultarAcervo(widget.api, widget.vidas, widget.filtro, () => mounted);

  void _atualizar() => setState(() => _dados = _buscar());

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Resultados do acervo'),
      actions: [
        IconButton(
          onPressed: _atualizar,
          tooltip: 'Atualizar',
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final encontrados = dados.where(
          (item) => item.arquivos?.isNotEmpty == true,
        );
        final falhas = dados.where((item) => item.arquivos == null);
        return ColunaCentral(
          largura: 760,
          children: [
            Text(
              widget.filtro.nome.isEmpty
                  ? widget.filtro.categoria.rotulo
                  : '“${widget.filtro.nome}” · ${widget.filtro.categoria.rotulo}',
              style: Theme.of(context).textTheme.headlineSmall,
            ),
            if (widget.filtro.periodo case final DateTimeRange periodo)
              Text(_rotuloPeriodoArquivos(context, periodo)),
            const SizedBox(height: 14),
            if (encontrados.isEmpty && falhas.isEmpty)
              const Aviso('Nenhum arquivo corresponde à busca.'),
            if (falhas.isNotEmpty)
              const Aviso(
                'Algumas realidades estão indisponíveis. Atualize para tentar novamente.',
              ),
            for (final item in encontrados)
              _cartaoRealidadeAcervo(
                context,
                widget.api,
                item.vida,
                widget.filtro,
                subtitulo: 'Ver arquivos encontrados',
              ),
            for (final item in falhas)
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

class _RecentesDoAcervoTela extends StatefulWidget {
  const _RecentesDoAcervoTela({required this.api, required this.vidas});
  final ParallelMeApi api;
  final List<Dados> vidas;

  @override
  State<_RecentesDoAcervoTela> createState() => _RecentesDoAcervoTelaState();
}

class _RecentesDoAcervoTelaState extends State<_RecentesDoAcervoTela> {
  _CategoriaAcervo _categoria = _CategoriaAcervo.todas;
  int _consulta = 0;
  late Future<List<_ArquivosNoAcervo>> _dados = _carregar();

  Future<List<_ArquivosNoAcervo>> _carregar() {
    final consulta = ++_consulta;
    return _consultarAcervo(widget.api, widget.vidas, (
      nome: '',
      categoria: _categoria,
      periodo: null,
    ), () => mounted && consulta == _consulta);
  }

  void _atualizar() => setState(() => _dados = _carregar());

  List<_ArquivoNoAcervo> _ordenar(List<_ArquivosNoAcervo> dados) {
    final arquivos = [
      for (final grupo in dados)
        for (final arquivo in grupo.arquivos ?? <Dados>[])
          (vida: grupo.vida, arquivo: arquivo),
    ];
    arquivos.sort((a, b) {
      final porData = DateTime.parse(b.arquivo['dataUpload'] as String)
          .compareTo(DateTime.parse(a.arquivo['dataUpload'] as String));
      if (porData != 0) return porData;
      return (a.arquivo['arquivoId'] as String).compareTo(
        b.arquivo['arquivoId'] as String,
      );
    });
    return arquivos.take(_limiteRecentes).toList();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Arquivos recentes'),
      actions: [
        IconButton(
          onPressed: _atualizar,
          tooltip: 'Atualizar arquivos',
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Column(
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 748),
            child: DropdownButtonFormField<_CategoriaAcervo>(
              decoration: const InputDecoration(labelText: 'Formato'),
              initialValue: _categoria,
              isExpanded: true,
              items: [
                for (final categoria in _CategoriaAcervo.values)
                  DropdownMenuItem(
                    value: categoria,
                    child: Text(categoria.rotulo),
                  ),
              ],
              onChanged: (categoria) {
                if (categoria == null || categoria == _categoria) return;
                setState(() {
                  _categoria = categoria;
                  _dados = _carregar();
                });
              },
            ),
          ),
        ),
        Expanded(child: _resultados()),
      ],
    ),
  );

  Widget _resultados() => Leitura(
    key: ValueKey(_categoria),
    futuro: _dados,
    recarregar: _atualizar,
    montar: (dados) {
      final arquivos = _ordenar(dados);
      final parcial = dados.any((item) => item.arquivos == null);
      return ColunaCentral(
        largura: 780,
        children: [
          if (parcial)
            const Aviso(
              'A lista inclui os arquivos das realidades disponíveis nesta consulta.',
            ),
          if (arquivos.isEmpty && !parcial)
            Aviso(
              _categoria == _CategoriaAcervo.todas
                  ? 'Ainda não há arquivos visíveis no acervo.'
                  : 'Nenhum arquivo recente neste formato.',
            ),
          for (final item in arquivos)
            Card(
              child: ListTile(
                leading: const Icon(Icons.attach_file_rounded, color: ciano),
                title: Text(item.arquivo['nomeOriginal'] as String),
                subtitle: Text(
                  "${item.vida['nome']} · ${item.arquivo['historia']}",
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrirAcervo(
                  context,
                  _ArquivoDetalhe(
                    api: widget.api,
                    rotaVida: _rotaVidaAcervo(item.vida),
                    arquivo: item.arquivo,
                  ),
                ),
              ),
            ),
        ],
      );
    },
  );
}

bool _podeAnexarNoAcervo(Dados vida) =>
    vida['statusVida'] == 1 && (vida['meuPapel'] == 1 || vida['meuPapel'] == 2);

class _RealidadeParaAnexoTela extends StatelessWidget {
  const _RealidadeParaAnexoTela({required this.api, required this.vidas});

  final ParallelMeApi api;
  final List<Dados> vidas;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Realidade do anexo')),
    body: ColunaCentral(
      largura: 720,
      children: [
        Text(
          'Em qual realidade a história está?',
          style: Theme.of(context).textTheme.headlineSmall,
        ),
        const SizedBox(height: 14),
        for (final vida in vidas)
          Card(
            child: ListTile(
              leading: const Icon(Icons.public_rounded, color: ciano),
              title: Text(vida['nome'] as String),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => _abrirAcervo(
                context,
                _HistoriaParaAnexoTela(api: api, vida: vida),
              ),
            ),
          ),
      ],
    ),
  );
}

class _HistoriaParaAnexoTela extends StatefulWidget {
  const _HistoriaParaAnexoTela({required this.api, required this.vida});
  final ParallelMeApi api;
  final Dados vida;

  @override
  State<_HistoriaParaAnexoTela> createState() => _HistoriaParaAnexoTelaState();
}

class _HistoriaParaAnexoTelaState extends State<_HistoriaParaAnexoTela> {
  final _busca = TextEditingController();
  String _termo = '';
  String? _erro;
  bool _abrindo = false;

  String get _rota => _rotaVidaAcervo(widget.vida);

  @override
  void dispose() {
    _busca.dispose();
    super.dispose();
  }

  Future<void> _anexar(Dados historia) async {
    if (_abrindo) return;
    setState(() {
      _abrindo = true;
      _erro = null;
    });
    try {
      final inicio = await widget.api.obter('$_rota/inicio');
      if (!mounted) return;
      if (!_podeAnexarNoAcervo(objeto(inicio['vida']))) {
        setState(
          () => _erro =
              'Seu acesso atual não permite anexar arquivos nesta realidade.',
        );
        return;
      }
      final id = Uri.encodeComponent(historia['historiaId'] as String);
      final salvou = await Navigator.of(context).push<bool>(
        MaterialPageRoute(
          builder: (_) => _EnviarAnexo(
            api: widget.api,
            rota: '$_rota/historias/$id/anexos',
          ),
        ),
      );
      if (salvou == true && mounted) {
        await _abrirAcervo(
          context,
          ArquivosRealidadeTela(
            api: widget.api,
            rotaVida: _rota,
            historiaId: id,
            gerenciaAnexos: true,
          ),
        );
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = false);
    }
  }

  void _buscar() {
    FocusScope.of(context).unfocus();
    setState(() => _termo = _busca.text.trim());
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('História do anexo')),
    body: ListaPaginada(
      api: widget.api,
      rota: Uri(
        path: '$_rota/historias',
        queryParameters: {if (_termo.isNotEmpty) 'busca': _termo},
      ).toString(),
      tamanhoPagina: 20,
      vazia: 'Nenhuma história encontrada nesta realidade.',
      cabecalho: [
        Text(
          widget.vida['nome'] as String,
          style: Theme.of(context).textTheme.headlineSmall,
        ),
        const SizedBox(height: 12),
        TextField(
          controller: _busca,
          maxLength: 120,
          enabled: !_abrindo,
          textInputAction: TextInputAction.search,
          decoration: InputDecoration(
            labelText: 'Buscar história',
            suffixIcon: IconButton(
              onPressed: _abrindo ? null : _buscar,
              tooltip: 'Buscar',
              icon: const Icon(Icons.search),
            ),
          ),
          onSubmitted: (_) => _buscar(),
        ),
        if (_erro case final String erro) Aviso(erro, erro: true),
        if (_abrindo) const LinearProgressIndicator(),
      ],
      montar: (historias) => Column(
        children: [
          for (final historia in historias)
            Card(
              child: ListTile(
                leading: const Icon(Icons.auto_stories_outlined, color: ciano),
                title: Text(historia['titulo'] as String),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: _abrindo ? null : () => _anexar(historia),
              ),
            ),
        ],
      ),
    ),
  );
}
