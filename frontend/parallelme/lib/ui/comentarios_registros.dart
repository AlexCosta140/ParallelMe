part of 'registros_vida.dart';

class _ComentariosTela extends StatefulWidget {
  const _ComentariosTela({
    required this.api,
    required this.rota,
    required this.usuario,
  });
  final ParallelMeApi api;
  final String rota;
  final String usuario;

  @override
  State<_ComentariosTela> createState() => _ComentariosTelaState();
}

class _ComentariosTelaState extends State<_ComentariosTela> {
  late Future<Dados> _resumo = widget.api.obter('${widget.rota}/resumo');
  int _versao = 0;
  bool _meus = false;
  void _atualizar() => setState(() {
    _resumo = widget.api.obter('${widget.rota}/resumo');
    _versao++;
  });

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Comentários')),
    body: Leitura(
      futuro: _resumo,
      recarregar: _atualizar,
      montar: (resumo) => ListaPaginada(
        api: widget.api,
        rota: _meus ? '${widget.rota}/meus' : widget.rota,
        versao: _versao,
        vazia: 'Nenhum comentário nesta lista.',
        cabecalho: [
          SwitchListTile(
            title: const Text('Mostrar meus comentários'),
            value: _meus,
            onChanged: (valor) => setState(() => _meus = valor),
          ),
          if (resumo['podeComentar'] == true)
            TextButton.icon(
              onPressed: () async {
                final mudou = await _abrirRegistroTela<bool>(
                  context,
                  _EditorComentario(api: widget.api, rota: widget.rota),
                );
                if (mounted && mudou == true) _atualizar();
              },
              icon: const Icon(Icons.add_comment_outlined),
              label: const Text('Novo comentário'),
            ),
        ],
        montar: (itens) => Column(
          children: [
            for (final item in itens)
              Card(
                child: ListTile(
                  title: Text(
                    item['texto'] as String? ?? 'Comentário indisponível',
                    maxLines: 3,
                    overflow: TextOverflow.ellipsis,
                  ),
                  subtitle: Text(
                    horarioFormatado(context, item['criadoEm'] as String),
                  ),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () async {
                    await _abrirRegistroTela<void>(
                      context,
                      _DetalheComentario(
                        origem: widget,
                        id: item['comentarioId'] as String,
                        podeComentar: resumo['podeComentar'] == true,
                        podeModerar: resumo['podeModerar'] == true,
                      ),
                    );
                    if (mounted) _atualizar();
                  },
                ),
              ),
          ],
        ),
      ),
    ),
  );
}

class _DetalheComentario extends StatefulWidget {
  const _DetalheComentario({
    required this.origem,
    required this.id,
    required this.podeComentar,
    required this.podeModerar,
  });
  final _ComentariosTela origem;
  final String id;
  final bool podeComentar;
  final bool podeModerar;

  @override
  State<_DetalheComentario> createState() => _DetalheComentarioState();
}

class _DetalheComentarioState extends State<_DetalheComentario> {
  ParallelMeApi get _api => widget.origem.api;
  String get _rota => '${widget.origem.rota}/${widget.id}';
  late Future<Dados> _dados = _api.obter(_rota);

  void _atualizar() => setState(() => _dados = _api.obter(_rota));

  Future<void> _editar(Dados? item) async {
    final mudou = await _abrirRegistroTela<bool>(
      context,
      _EditorComentario(
        api: _api,
        rota: item == null ? '$_rota/respostas' : _rota,
        item: item,
      ),
    );
    if (mounted && mudou == true) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Detalhe do comentário')),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (item) {
        final texto = item['texto'] as String?;
        final principal = item['paiId'] == null;
        final cabecalho = <Widget>[
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                SelectableText(texto ?? 'Comentário indisponível'),
                Text(horarioFormatado(context, item['criadoEm'] as String)),
                Wrap(
                  spacing: 8,
                  children: [
                    if (principal &&
                        texto != null &&
                        item['oculto'] != true &&
                        widget.podeComentar)
                      TextButton(
                        onPressed: () => _editar(null),
                        child: const Text('Responder'),
                      ),
                    if (texto != null &&
                        item['oculto'] != true &&
                        widget.podeComentar &&
                        item['autorId'] == widget.origem.usuario)
                      TextButton(
                        onPressed: () => _editar(item),
                        child: const Text('Editar comentário'),
                      ),
                    if (widget.podeModerar)
                      TextButton(
                        onPressed: () => _abrirRegistroTela<void>(
                          context,
                          _ModeracaoComentario(api: _api, rota: _rota),
                        ),
                        child: const Text('Histórico de moderação'),
                      ),
                  ],
                ),
              ],
            ),
          ),
        ];
        if (!principal) return ColunaCentral(children: cabecalho);
        return ListaPaginada(
          api: _api,
          rota: '$_rota/respostas',
          vazia: 'Nenhuma resposta disponível.',
          cabecalho: cabecalho,
          montar: (respostas) => Column(
            children: [
              for (final resposta in respostas)
                Card(
                  child: ListTile(
                    title: Text(
                      resposta['texto'] as String? ?? 'Resposta indisponível',
                    ),
                    subtitle: Text(
                      horarioFormatado(context, resposta['criadoEm'] as String),
                    ),
                    onTap: () async {
                      await _abrirRegistroTela<void>(
                        context,
                        _DetalheComentario(
                          origem: widget.origem,
                          id: resposta['comentarioId'] as String,
                          podeComentar: widget.podeComentar,
                          podeModerar: widget.podeModerar,
                        ),
                      );
                      if (mounted) _atualizar();
                    },
                  ),
                ),
            ],
          ),
        );
      },
    ),
  );
}

class _EditorComentario extends StatefulWidget {
  const _EditorComentario({required this.api, required this.rota, this.item});
  final ParallelMeApi api;
  final String rota;
  final Dados? item;

  @override
  State<_EditorComentario> createState() => _EditorComentarioState();
}

class _EditorComentarioState extends State<_EditorComentario> {
  final _form = GlobalKey<FormState>();
  late final _texto = TextEditingController(
    text: widget.item?['texto'] as String?,
  );
  var _idempotencia = novoUuid();
  String? _textoTentado;
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _texto.dispose();
    super.dispose();
  }

  Future<void> _salvar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final texto = _texto.text.trim();
    if (_textoTentado != null && _textoTentado != texto)
      _idempotencia = novoUuid();
    _textoTentado = texto;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final item = widget.item;
      await widget.api.gravar(item == null ? 'POST' : 'PUT', widget.rota, {
        'texto': texto,
        if (item == null)
          'idempotencia': _idempotencia
        else
          'versaoRegistro': item['versaoRegistro'],
      });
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
          widget.item != null
              ? 'Editar comentário'
              : widget.rota.endsWith('/respostas')
              ? 'Responder comentário'
              : 'Novo comentário',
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
                    controller: _texto,
                    enabled: !_ocupado,
                    minLines: 4,
                    maxLines: 10,
                    maxLength: 2000,
                    decoration: const InputDecoration(labelText: 'Comentário'),
                    validator: (texto) => texto?.trim().isNotEmpty == true
                        ? null
                        : 'Escreva um comentário.',
                  ),
                  FilledButton(
                    onPressed: _ocupado ? null : _salvar,
                    child: const Text('Salvar comentário'),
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

class _ModeracaoComentario extends StatelessWidget {
  const _ModeracaoComentario({required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Histórico de moderação')),
    body: ListaPaginada(
      api: api,
      rota: '$rota/moderacao/historico',
      vazia: 'Nenhum evento de moderação registrado.',
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                title: Text(
                  (item['acao'] as String).replaceAll('_', ' ').toLowerCase(),
                ),
                subtitle: Text(
                  [
                    horarioFormatado(context, item['criadoEm'] as String),
                    if (item['motivo'] case final String motivo) motivo,
                  ].join('\n'),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}
