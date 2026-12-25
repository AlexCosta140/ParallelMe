part of 'registros_vida.dart';

class _CategoriasRegistroTela extends StatefulWidget {
  const _CategoriasRegistroTela({
    required this.api,
    required this.caminho,
    required this.tipo,
  });
  final ParallelMeApi api;
  final String caminho;
  final TipoRegistro tipo;

  @override
  State<_CategoriasRegistroTela> createState() =>
      _CategoriasRegistroTelaState();
}

class _CategoriasRegistroTelaState extends State<_CategoriasRegistroTela> {
  int _versao = 0;
  bool _incluirInativas = false;

  Future<void> _editar([Dados? item]) async {
    final alterou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _EditarCategoriaRegistro(
          api: widget.api,
          caminho: widget.caminho,
          item: item,
        ),
      ),
    );
    if (mounted && alterou == true) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text('Categorias de ${widget.tipo.plural}')),
    body: ListaPaginada(
      api: widget.api,
      rota: '${widget.caminho}?incluirInativas=$_incluirInativas',
      versao: _versao,
      vazia: 'Nenhuma categoria disponível.',
      cabecalho: [
        Align(
          alignment: Alignment.centerLeft,
          child: FilledButton.icon(
            onPressed: () => _editar(),
            icon: const Icon(Icons.add_rounded),
            label: const Text('Nova categoria'),
          ),
        ),
        SwitchListTile(
          title: const Text('Incluir categorias inativas'),
          value: _incluirInativas,
          onChanged: (valor) => setState(() => _incluirInativas = valor),
        ),
      ],
      montar: (categorias) => Column(
        children: [
          for (final item in categorias)
            Card(
              child: ListTile(
                leading: Icon(
                  item['categoriaSistema'] == true
                      ? Icons.lock_outline_rounded
                      : Icons.label_outline_rounded,
                  color: ciano,
                ),
                title: Text(item['nome'] as String),
                subtitle: Text(
                  [
                    if (item['categoriaSistema'] == true)
                      'Categoria do sistema',
                    if (item['ativa'] != true) 'Inativa',
                    if (item['descricao'] case final String descricao
                        when descricao.isNotEmpty)
                      descricao,
                  ].join(' · '),
                ),
                trailing: item['categoriaSistema'] == true
                    ? null
                    : const Icon(Icons.chevron_right_rounded),
                onTap: item['categoriaSistema'] == true
                    ? null
                    : () => _editar(item),
              ),
            ),
        ],
      ),
    ),
  );
}

class _EditarCategoriaRegistro extends StatefulWidget {
  const _EditarCategoriaRegistro({
    required this.api,
    required this.caminho,
    this.item,
  });
  final ParallelMeApi api;
  final String caminho;
  final Dados? item;

  @override
  State<_EditarCategoriaRegistro> createState() =>
      _EditarCategoriaRegistroState();
}

class _EditarCategoriaRegistroState extends State<_EditarCategoriaRegistro> {
  final _form = GlobalKey<FormState>();
  late final _nome = TextEditingController(
    text: widget.item?['nome'] as String?,
  );
  late final _descricao = TextEditingController(
    text: widget.item?['descricao'] as String?,
  );
  late final _ordem = TextEditingController(
    text: "${widget.item?['ordemExibicao'] ?? 0}",
  );
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _nome.dispose();
    _descricao.dispose();
    _ordem.dispose();
    super.dispose();
  }

  Future<void> _gravar({bool desativar = false}) async {
    if (_ocupado || (!desativar && !_form.currentState!.validate())) return;
    if (desativar &&
        !await revisarAcao(
          context,
          titulo: 'Desativar categoria',
          item: widget.item?['nome'] as String? ?? 'Categoria selecionada',
          efeito: 'Ela deixará de aparecer entre as opções ativas.',
          confirmar: 'Desativar',
          icone: Icons.category_outlined,
        ))
      return;
    if (!mounted || _ocupado) return;
    if (!desativar) {
      final confirmou = await revisarAcao(
        context,
        titulo: 'Revisar categoria de registro',
        item: _nome.text.trim(),
        efeito: 'A categoria será exibida com este nome na organização dos registros.',
        confirmar: 'Salvar categoria',
        icone: Icons.category_outlined,
        dados: [('Ordem de exibição', _ordem.text.trim())],
      );
      if (!confirmou || !mounted || _ocupado) return;
    }
    final item = widget.item;
    final rota = item == null
        ? widget.caminho
        : "${widget.caminho}/${item['categoriaId']}";
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      if (desativar) {
        await widget.api.excluir(rota);
      } else {
        await widget.api.gravar(item == null ? 'POST' : 'PUT', rota, {
          'nome': _nome.text.trim(),
          'descricao': _descricao.text.trim(),
          'ordemExibicao': int.parse(_ordem.text.trim()),
          if (item != null) 'icone': item['icone'],
          if (item != null) 'cor': item['cor'],
        });
      }
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        setState(
          () =>
              _erro = erro is ApiFalha && erro.codigo == 'CATEGORIA_NOME_EM_USO'
              ? 'Já existe uma categoria com esse nome.'
              : erroVisivel(erro),
        );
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
          widget.item == null ? 'Nova categoria' : 'Editar categoria',
        ),
      ),
      body: ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Form(
              key: _form,
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  TextFormField(
                    controller: _nome,
                    enabled: !_ocupado,
                    maxLength: 100,
                    decoration: const InputDecoration(labelText: 'Nome'),
                    validator: (texto) => texto == null || texto.trim().isEmpty
                        ? 'Informe o nome.'
                        : null,
                  ),
                  TextFormField(
                    controller: _descricao,
                    enabled: !_ocupado,
                    maxLength: 500,
                    maxLines: 3,
                    decoration: const InputDecoration(
                      labelText: 'Descrição (opcional)',
                    ),
                  ),
                  TextFormField(
                    controller: _ordem,
                    enabled: !_ocupado,
                    maxLength: 11,
                    keyboardType: const TextInputType.numberWithOptions(
                      signed: true,
                    ),
                    decoration: const InputDecoration(
                      labelText: 'Ordem de exibição',
                    ),
                    validator: (texto) {
                      final ordem = int.tryParse(texto?.trim() ?? '');
                      return ordem == null ||
                              ordem < -2147483648 ||
                              ordem > 2147483647
                          ? 'Informe uma ordem válida.'
                          : null;
                    },
                  ),
                  Wrap(
                    spacing: 8,
                    children: [
                      FilledButton(
                        onPressed: _ocupado ? null : () => _gravar(),
                        child: Text(
                          widget.item?['ativa'] == false
                              ? 'Salvar e reativar'
                              : 'Salvar categoria',
                        ),
                      ),
                      if (widget.item?['ativa'] == true)
                        TextButton(
                          onPressed: _ocupado
                              ? null
                              : () => _gravar(desativar: true),
                          child: const Text('Desativar'),
                        ),
                    ],
                  ),
                ],
              ),
            ),
          ),
          if (_ocupado) const LinearProgressIndicator(),
          if (_erro != null) Aviso(_erro!, erro: true),
        ],
      ),
    ),
  );
}
