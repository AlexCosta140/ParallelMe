part of 'pesquisa_vida.dart';

class _PesquisaHistoricoVida extends StatefulWidget {
  const _PesquisaHistoricoVida({
    required this.api,
    required this.rotaVida,
    required this.vidaNome,
    required this.abrir,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String vidaNome;
  final Future<bool?> Function(TipoRegistro, String) abrir;

  @override
  State<_PesquisaHistoricoVida> createState() => _PesquisaHistoricoVidaState();
}

class _PesquisaHistoricoVidaState extends State<_PesquisaHistoricoVida> {
  final _campo = TextEditingController();
  final _form = GlobalKey<FormState>();
  final _fontes = <Dados>[];
  ({String pergunta, String hojeLocal})? _consulta;
  Dados? _resposta;
  String? _erro;
  int _pagina = 0;
  bool _buscando = false;
  bool _abrindo = false;

  @override
  void dispose() {
    _campo.dispose();
    super.dispose();
  }

  Future<void> _buscar([String? sugestao]) async {
    if (_buscando || _abrindo) return;
    if (sugestao != null) _campo.text = sugestao;
    if (!_form.currentState!.validate()) return;
    FocusScope.of(context).unfocus();
    final hoje = noFusoPreferido(context, DateTime.now());
    _consulta = (pergunta: _campo.text.trim(), hojeLocal: diaIso(hoje));
    await _carregar(reiniciar: true);
  }

  Future<void> _carregar({required bool reiniciar}) async {
    final consulta = _consulta;
    if (consulta == null || _buscando) return;
    final pagina = reiniciar ? 1 : _pagina + 1;
    setState(() {
      _buscando = true;
      _erro = null;
      if (reiniciar) {
        _resposta = null;
        _pagina = 0;
        _fontes.clear();
      }
    });
    try {
      final resposta = objeto(
        await widget.api.gravar(
          'POST',
          '${widget.rotaVida}/pesquisa/linguagem-natural',
          {
            'pergunta': consulta.pergunta,
            'hojeLocal': consulta.hojeLocal,
            'pagina': pagina,
          },
        ),
      );
      final fontes = lista(resposta['fontes']);
      if (!mounted) return;
      setState(() {
        _resposta = resposta;
        _pagina = pagina;
        final recebidos = _fontes.map((f) => (f['tipo'], f['id'])).toSet();
        _fontes.addAll(
          fontes.where((f) => recebidos.add((f['tipo'], f['id']))),
        );
      });
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _buscando = false);
    }
  }

  Future<void> _abrir(Dados fonte) async {
    if (_abrindo || _buscando) return;
    final tipo = switch (fonte['tipo']) {
      'historia' => TipoRegistro.historia,
      'memoria' => TipoRegistro.memoria,
      _ => null,
    };
    if (tipo == null || fonte['id'] is! String) return;
    setState(() => _abrindo = true);
    try {
      final alterou = await widget.abrir(tipo, fonte['id'] as String);
      if (mounted && alterou == true) await _carregar(reiniciar: true);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = false);
    }
  }

  String? _periodo(BuildContext context, Dados resposta) {
    final de = resposta['de'] as String?;
    final ate = resposta['ate'] as String?;
    if (de == null && ate == null) return null;
    if (de == null) return 'Até ${prazoFormatado(context, ate!)}';
    if (ate == null) return 'A partir de ${prazoFormatado(context, de)}';
    final primeiro = prazoFormatado(context, de);
    return de == ate ? primeiro : '$primeiro a ${prazoFormatado(context, ate)}';
  }

  @override
  Widget build(BuildContext context) {
    final resposta = _resposta;
    final consulta = _consulta;
    final tema = Theme.of(context);
    final periodo = resposta == null ? null : _periodo(context, resposta);
    final apenas = switch (resposta?['tipo']) {
      'historia' => 'Histórias',
      'memoria' => 'Memórias',
      _ => null,
    };
    return ColunaCentral(
      largura: 900,
      children: [
        PainelCosmos(
          child: Form(
            key: _form,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text(
                  widget.vidaNome,
                  style: TextStyle(color: tema.colorScheme.primary),
                ),
                const SizedBox(height: 8),
                TextFormField(
                  controller: _campo,
                  textInputAction: TextInputAction.search,
                  textCapitalization: TextCapitalization.sentences,
                  maxLength: 280,
                  minLines: 1,
                  maxLines: 3,
                  onFieldSubmitted: (_) => _buscar(),
                  validator: (texto) => (texto?.trim().length ?? 0) < 2
                      ? 'Digite uma pergunta ou um assunto.'
                      : null,
                  decoration: const InputDecoration(
                    labelText: 'Sua pergunta',
                    hintText: 'O que registrei sobre uma mudança de trabalho?',
                    prefixIcon: Icon(Icons.manage_search_rounded),
                  ),
                ),
                if (consulta == null)
                  Wrap(
                    spacing: 8,
                    runSpacing: 6,
                    children: [
                      for (final (rotulo, pergunta) in const [
                        ('Viagens', 'O que registrei sobre viagens?'),
                        (
                          'Memórias do ano passado',
                          'Quais são as memórias do ano passado?',
                        ),
                      ])
                        ActionChip(
                          label: Text(rotulo),
                          onPressed: _buscando ? null : () => _buscar(pergunta),
                        ),
                    ],
                  ),
                const SizedBox(height: 10),
                Align(
                  alignment: Alignment.centerLeft,
                  child: FilledButton.icon(
                    onPressed: _buscando || _abrindo ? null : _buscar,
                    icon: const Icon(Icons.search_rounded),
                    label: const Text('Buscar no histórico'),
                  ),
                ),
              ],
            ),
          ),
        ),
        if (_buscando || _abrindo) ...[
          const SizedBox(height: 12),
          const LinearProgressIndicator(),
        ],
        if (_erro case final String erro) ...[
          const SizedBox(height: 12),
          Aviso(erro, erro: true),
        ],
        if (resposta != null && consulta != null) ...[
          const SizedBox(height: 20),
          Text(
            'Resultados para “${consulta.pergunta}”',
            style: tema.textTheme.titleLarge,
          ),
          if (apenas != null || periodo != null)
            Padding(
              padding: const EdgeInsets.only(top: 6),
              child: Text([?apenas, ?periodo].join(' · ')),
            ),
          const SizedBox(height: 10),
          if (_fontes.isEmpty)
            const Aviso(
              'Nenhum registro encontrado. Tente outro assunto ou um período mais amplo.',
            ),
          for (final fonte in _fontes)
            _cartao(fonte, resposta['totalGrupos'] as int? ?? 0),
          if (resposta['temMais'] == true)
            Align(
              alignment: Alignment.center,
              child: OutlinedButton(
                onPressed: _buscando || _abrindo
                    ? null
                    : () => _carregar(reiniciar: false),
                child: const Text('Ver mais resultados'),
              ),
            ),
        ],
      ],
    );
  }

  Widget _cartao(Dados fonte, int grupos) {
    final historia = fonte['tipo'] == 'historia';
    final trecho = fonte['trecho'] as String? ?? '';
    final parcial = (fonte['grupos'] as int? ?? 0) < grupos;
    return Card(
      child: ListTile(
        contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
        leading: Icon(
          historia
              ? Icons.auto_stories_outlined
              : Icons.psychology_alt_outlined,
          color: historia ? ciano : violeta,
        ),
        title: Text(fonte['titulo'] as String? ?? 'Registro'),
        subtitle: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              [
                historia ? 'História' : 'Memória',
                if (fonte['dataReferencia'] case final String data)
                  prazoFormatado(context, data),
                if (parcial) 'Correspondência parcial',
              ].join(' · '),
            ),
            if (trecho.isNotEmpty)
              Padding(
                padding: const EdgeInsets.only(top: 4),
                child: Text(
                  trecho,
                  maxLines: 5,
                  overflow: TextOverflow.ellipsis,
                ),
              ),
          ],
        ),
        trailing: const Icon(Icons.chevron_right_rounded),
        onTap: _buscando || _abrindo ? null : () => _abrir(fonte),
      ),
    );
  }
}
