part of 'registros_vida.dart';

String _autorComentario(Dados item, String usuario) =>
    item['autorId'] == usuario
    ? 'Você'
    : item['autorNome'] as String? ?? 'Participante';

class _ComentariosTela extends StatefulWidget {
  const _ComentariosTela({
    required this.api,
    required this.rota,
    required this.usuario,
    this.ocultos = false,
  });
  final ParallelMeApi api;
  final String rota;
  final String usuario;
  final bool ocultos;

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
    appBar: AppBar(
      title: Text(widget.ocultos ? 'Comentários ocultos' : 'Comentários'),
    ),
    body: Leitura(
      futuro: _resumo,
      recarregar: _atualizar,
      montar: (resumo) {
        if (widget.ocultos && resumo['podeModerar'] != true) {
          return const Center(child: Aviso('A moderação não está disponível.'));
        }
        return ListaPaginada(
          api: widget.api,
          rota: widget.ocultos
              ? '${widget.rota}/ocultos'
              : (_meus ? '${widget.rota}/meus' : widget.rota),
          versao: _versao,
          vazia: 'Nenhum comentário nesta lista.',
          cabecalho: [
            if (!widget.ocultos)
              SwitchListTile(
                title: const Text('Mostrar meus comentários'),
                value: _meus,
                onChanged: (valor) => setState(() => _meus = valor),
              ),
            if (!widget.ocultos && resumo['podeModerar'] == true)
              TextButton.icon(
                onPressed: () async {
                  await _abrirRegistroTela<void>(
                    context,
                    _ComentariosTela(
                      api: widget.api,
                      rota: widget.rota,
                      usuario: widget.usuario,
                      ocultos: true,
                    ),
                  );
                  if (mounted) _atualizar();
                },
                icon: const Icon(Icons.visibility_off_outlined),
                label: const Text('Comentários ocultos'),
              ),
            if (!widget.ocultos && resumo['podeComentar'] == true)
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
                      "${_autorComentario(item, widget.usuario)} · "
                      "${horarioFormatado(context, item['criadoEm'] as String)}",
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
        );
      },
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
  bool _ocupado = false;
  String? _erro;

  Future<void> _alterar(Dados item, String acao) async {
    if (_ocupado) return;
    if (acao == 'fixacao') {
      final confirmou = await revisarAcao(
        context,
        titulo: 'Revisar fixação do comentário',
        item: 'Comentário selecionado',
        efeito: 'O comentário ficará em destaque na discussão do registro.',
        confirmar: 'Fixar comentário',
        icone: Icons.push_pin_outlined,
        dados: [
          if (item['texto'] case final String texto) ('Comentário', texto),
        ],
      );
      if (!confirmou || !mounted || _ocupado) return;
    }
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await _api.gravar(acao == 'fixacao' ? 'PUT' : 'POST', '$_rota/$acao', {
        'versaoRegistro': item['versaoRegistro'],
      });
      if (!mounted) return;
      if (acao == 'exclusao') {
        Navigator.of(context).pop();
      } else {
        _atualizar();
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _ocultar(Dados item) async {
    final mudou = await _abrirRegistroTela<bool>(
      context,
      _OcultarComentario(api: _api, rota: _rota, item: item),
    );
    if (mounted && mudou == true) _atualizar();
  }

  Future<void> _restaurar(Dados item) async {
    if (await revisarAcao(
          context,
          titulo: 'Restaurar comentário',
          item: 'Comentário selecionado',
          efeito: 'O comentário voltará a aparecer para quem tem acesso ao registro.',
          confirmar: 'Restaurar',
          icone: Icons.restore_rounded,
          dados: [
            if (item['texto'] case final String texto) ('Comentário', texto),
          ],
        ) &&
        mounted) {
      await _alterar(item, 'restauracao');
    }
  }

  Future<void> _excluir(Dados item) async {
    final confirmou = await revisarAcao(
      context,
      titulo: 'Excluir comentário',
      item: 'Seu comentário',
      efeito: item['paiId'] == null
          ? 'O comentário e as respostas deixarão de aparecer na discussão.'
          : 'A resposta deixará de aparecer na discussão.',
      confirmar: 'Excluir comentário',
      icone: Icons.delete_outline_rounded,
      dados: [('Comentário', item['texto'] as String)],
    );
    if (confirmou && mounted) await _alterar(item, 'exclusao');
  }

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
        final proprio = item['autorId'] == widget.origem.usuario;
        final cabecalho = <Widget>[
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                SelectableText(texto ?? 'Comentário indisponível'),
                Text(
                  "${_autorComentario(item, widget.origem.usuario)} · "
                  "${horarioFormatado(context, item['criadoEm'] as String)}",
                ),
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
                        proprio)
                      TextButton(
                        onPressed: () => _editar(item),
                        child: const Text('Editar comentário'),
                      ),
                    if (texto != null && widget.podeComentar && proprio)
                      TextButton(
                        onPressed: _ocupado ? null : () => _excluir(item),
                        child: const Text('Excluir comentário'),
                      ),
                    if (widget.podeModerar && texto != null) ...[
                      if (item['oculto'] == true)
                        TextButton(
                          onPressed: _ocupado ? null : () => _restaurar(item),
                          child: const Text('Restaurar comentário'),
                        )
                      else ...[
                        if (principal)
                          TextButton(
                            onPressed: _ocupado
                                ? null
                                : () => _alterar(
                                    item,
                                    item['fixado'] == true
                                        ? 'desfixacao'
                                        : 'fixacao',
                                  ),
                            child: Text(
                              item['fixado'] == true ? 'Desfixar' : 'Fixar',
                            ),
                          ),
                        TextButton(
                          onPressed: _ocupado ? null : () => _ocultar(item),
                          child: const Text('Ocultar comentário'),
                        ),
                      ],
                    ],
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
          if (_erro case final String erro) Aviso(erro, erro: true),
        ];
        if (!principal || item['oculto'] == true)
          return ColunaCentral(children: cabecalho);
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
                      "${_autorComentario(resposta, widget.origem.usuario)} · "
                      "${horarioFormatado(context, resposta['criadoEm'] as String)}",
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
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar comentário',
      item: 'Discussão do registro',
      efeito:
          'O comentário será exibido conforme as permissões desta discussão.',
      confirmar: 'Publicar comentário',
      icone: Icons.comment_outlined,
      dados: [('Comentário', texto)],
    );
    if (!confirmou || !mounted || _ocupado) return;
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

class _OcultarComentario extends StatefulWidget {
  const _OcultarComentario({
    required this.api,
    required this.rota,
    required this.item,
  });
  final ParallelMeApi api;
  final String rota;
  final Dados item;

  @override
  State<_OcultarComentario> createState() => _OcultarComentarioState();
}

class _OcultarComentarioState extends State<_OcultarComentario> {
  final _form = GlobalKey<FormState>();
  final _motivo = TextEditingController();
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _motivo.dispose();
    super.dispose();
  }

  Future<void> _enviar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar ocultação de comentário',
      item: 'Moderação do registro',
      efeito: 'O comentário ficará oculto para os leitores da discussão.',
      confirmar: 'Ocultar comentário',
      icone: Icons.visibility_off_outlined,
      dados: [('Motivo', _motivo.text.trim())],
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('POST', '${widget.rota}/ocultacao', {
        'versaoRegistro': widget.item['versaoRegistro'],
        'motivo': _motivo.text.trim(),
      });
      if (mounted) Navigator.pop(context, true);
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
      appBar: AppBar(title: const Text('Ocultar comentário')),
      body: Form(
        key: _form,
        child: ColunaCentral(
          largura: 680,
          children: [
            const Aviso('O motivo ficará no histórico de moderação.'),
            const SizedBox(height: 12),
            TextFormField(
              controller: _motivo,
              enabled: !_ocupado,
              maxLength: 500,
              maxLines: 4,
              decoration: const InputDecoration(
                labelText: 'Motivo da moderação',
              ),
              validator: (valor) =>
                  (valor ?? '').trim().isEmpty ? 'Informe o motivo.' : null,
            ),
            if (_erro case final String erro) Aviso(erro, erro: true),
            AcaoPrincipal(
              'Confirmar ocultação',
              ocupado: _ocupado,
              acao: _enviar,
            ),
          ],
        ),
      ),
    ),
  );
}
