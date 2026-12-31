import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'realidade.dart';

const _rota = 'api/vidas/categorias';

class CategoriasRealidadesTela extends StatefulWidget {
  const CategoriasRealidadesTela({
    super.key,
    required this.api,
    this.usuarioId,
  });
  final ParallelMeApi api;
  final String? usuarioId;

  @override
  State<CategoriasRealidadesTela> createState() => _CategoriasRealidadesState();
}

class _CategoriasRealidadesState extends State<CategoriasRealidadesTela> {
  bool _inativas = false;
  late Future<List<Dados>> _dados = _carregar();

  Future<List<Dados>> _carregar() =>
      widget.api.listar('$_rota?incluirInativas=$_inativas');

  void _atualizar() => setState(() => _dados = _carregar());

  Future<void> _abrir([String? id]) async {
    final mudou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _EditarCategoria(api: widget.api, id: id),
      ),
    );
    if (mounted && mudou == true) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Categorias de realidades')),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (itens) => ColunaCentral(
        largura: 780,
        children: [
          SwitchListTile(
            title: const Text('Mostrar categorias inativas'),
            value: _inativas,
            onChanged: (valor) => setState(() {
              _inativas = valor;
              _dados = _carregar();
            }),
          ),
          Align(
            alignment: Alignment.centerLeft,
            child: FilledButton.icon(
              onPressed: () => _abrir(),
              icon: const Icon(Icons.add_rounded),
              label: const Text('Nova categoria'),
            ),
          ),
          const SizedBox(height: 12),
          if (itens.isEmpty) const Aviso('Nenhuma categoria disponível.'),
          for (final item in itens)
            Card(
              child: ListTile(
                leading: Icon(
                  item['ehSistema'] == true
                      ? Icons.lock_outline_rounded
                      : Icons.label_outline_rounded,
                  color: ciano,
                ),
                title: Text(item['nome'] as String),
                subtitle: Text(
                  [
                    if (item['ehSistema'] == true) 'Categoria do sistema',
                    if (item['ativa'] == false) 'Inativa',
                    if (item['descricao'] case final String descricao
                        when descricao.isNotEmpty)
                      descricao,
                  ].join(' · '),
                ),
                trailing: item['ehSistema'] != true
                    ? IconButton(
                        tooltip: 'Editar categoria',
                        onPressed: () => _abrir(item['categoriaVidaId'] as String),
                        icon: const Icon(Icons.edit_outlined),
                      )
                    : null,
                onTap: switch (widget.usuarioId) {
                  final String usuarioId =>
                    () => Navigator.of(context).push<void>(
                      MaterialPageRoute(
                        builder: (_) => _RealidadesPorCategoriaTela(
                          api: widget.api,
                          usuarioId: usuarioId,
                          categoria: item,
                        ),
                      ),
                    ),
                  _ => null,
                },
              ),
            ),
        ],
      ),
    ),
  );
}

class _EditarCategoria extends StatefulWidget {
  const _EditarCategoria({required this.api, this.id});
  final ParallelMeApi api;
  final String? id;

  @override
  State<_EditarCategoria> createState() => _EditarCategoriaState();
}

class _EditarCategoriaState extends State<_EditarCategoria> {
  final _form = GlobalKey<FormState>();
  final _nome = TextEditingController();
  final _descricao = TextEditingController();
  final _ordem = TextEditingController(text: '0');
  late Future<Dados> _dados = _carregar();
  bool _ocupado = false;
  String? _erro;
  String get _caminho => widget.id == null ? _rota : '$_rota/${widget.id}';

  Future<Dados> _carregar() async {
    if (widget.id == null) return {};
    final dados = await widget.api.obter(_caminho);
    if (mounted) {
      _nome.text = dados['nome'] as String;
      _descricao.text = dados['descricao'] as String? ?? '';
      _ordem.text = "${dados['ordemExibicao']}";
    }
    return dados;
  }

  @override
  void dispose() {
    _nome.dispose();
    _descricao.dispose();
    _ordem.dispose();
    super.dispose();
  }

  Future<void> _executar(Future<Object?> Function() acao) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await acao();
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        setState(
          () => _erro = switch (erro) {
            ApiFalha(codigo: 'CATEGORIA_NOME_DUPLICADO') =>
              'Já existe uma categoria com esse nome.',
            ApiFalha(codigo: 'CATEGORIA_LIMITE_ATINGIDO') =>
              'O limite de categorias ativas da conta foi atingido.',
            _ => erroVisivel(erro),
          },
        );
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _salvar(Dados dados) async {
    if (!_form.currentState!.validate()) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar categoria de realidade',
      item: _nome.text.trim(),
      efeito: 'A categoria será exibida com este nome na organização do Multiverso.',
      confirmar: 'Salvar categoria',
      icone: Icons.category_outlined,
      dados: [('Ordem de exibição', _ordem.text.trim())],
    );
    if (!confirmou || !mounted) return;
    await _executar(
      () => widget.api.gravar(widget.id == null ? 'POST' : 'PUT', _caminho, {
        'nome': _nome.text.trim(),
        'descricao': _descricao.text.trim(),
        'ordemExibicao': int.parse(_ordem.text.trim()),
        'icone': dados['icone'],
        'cor': dados['cor'],
      }),
    );
  }

  Future<void> _alternar(bool ativa) async {
    if (ativa &&
        !await revisarAcao(
          context,
          titulo: 'Desativar categoria',
          item: _nome.text.trim(),
          efeito: 'Ela deixará de aparecer entre as opções ativas.',
          confirmar: 'Desativar',
          icone: Icons.category_outlined,
        ))
      return;
    if (!mounted) return;
    await _executar(
      () => ativa
          ? widget.api.excluir(_caminho)
          : widget.api.gravar('POST', '$_caminho/reativar', {}),
    );
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(
        title: Text(widget.id == null ? 'Nova categoria' : 'Editar categoria'),
      ),
      body: Leitura(
        futuro: _dados,
        recarregar: () => setState(() => _dados = _carregar()),
        montar: (dados) => ColunaCentral(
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
                      validator: (texto) =>
                          texto == null || texto.trim().isEmpty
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
                      maxLength: 6,
                      keyboardType: const TextInputType.numberWithOptions(
                        signed: true,
                      ),
                      decoration: const InputDecoration(
                        labelText: 'Ordem de exibição',
                      ),
                      validator: (texto) {
                        final ordem = int.tryParse(texto?.trim() ?? '');
                        return ordem == null || ordem < -32768 || ordem > 32767
                            ? 'Informe uma ordem válida.'
                            : null;
                      },
                    ),
                    Wrap(
                      spacing: 8,
                      children: [
                        FilledButton(
                          onPressed: _ocupado ? null : () => _salvar(dados),
                          child: const Text('Salvar categoria'),
                        ),
                        if (widget.id != null)
                          TextButton(
                            onPressed: _ocupado
                                ? null
                                : () => _alternar(dados['ativa'] == true),
                            child: Text(
                              dados['ativa'] == true ? 'Desativar' : 'Reativar',
                            ),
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
    ),
  );
}

class _RealidadesPorCategoriaTela extends StatefulWidget {
  const _RealidadesPorCategoriaTela({
    required this.api,
    required this.usuarioId,
    required this.categoria,
  });

  final ParallelMeApi api;
  final String usuarioId;
  final Dados categoria;

  @override
  State<_RealidadesPorCategoriaTela> createState() =>
      _RealidadesPorCategoriaTelaState();
}

class _RealidadesPorCategoriaTelaState extends State<_RealidadesPorCategoriaTela> {
  bool _inativas = false;
  int _acesso = 0;
  late Future<Dados> _dados = _carregar();

  Future<Dados> _carregar() => widget.api.obter(
    Uri(
      path: 'api/vidas',
      queryParameters: {
        'categoriaVidaId': widget.categoria['categoriaVidaId'] as String,
        if (_inativas) 'incluirInativas': 'true',
        if (_acesso == 1) 'somenteProprias': 'true',
        if (_acesso == 2) 'somenteCompartilhadas': 'true',
      },
    ).toString(),
  );

  void _atualizar() => setState(() => _dados = _carregar());

  Future<void> _abrir(Dados item) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => RealidadeTela(
          api: widget.api,
          vidaId: item['vidaId'] as String,
          usuarioId: widget.usuarioId,
        ),
      ),
    );
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(widget.categoria['nome'] as String)),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final vidas = lista(dados['vidas']);
        return ColunaCentral(
          largura: 780,
          children: [
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (final (id, titulo) in const [
                  (0, 'Todas'),
                  (1, 'Minhas realidades'),
                  (2, 'Compartilhadas comigo'),
                ])
                  ChoiceChip(
                    label: Text(titulo),
                    selected: _acesso == id,
                    onSelected: (_) {
                      _acesso = id;
                      _atualizar();
                    },
                  ),
              ],
            ),
            SwitchListTile(
              title: const Text('Mostrar inativas'),
              value: _inativas,
              onChanged: (valor) {
                _inativas = valor;
                _atualizar();
              },
            ),
            if (vidas.isEmpty) const Aviso('Nenhuma realidade nesta categoria e filtro.'),
            for (final item in vidas)
              Card(
                child: ListTile(
                  leading: const Icon(Icons.public_rounded, color: ciano),
                  title: Text(item['nome'] as String),
                  subtitle: Text(
                    item['statusVida'] == 2
                        ? 'Inativa'
                        : item['souProprietario'] == true
                        ? 'Minha realidade'
                        : 'Compartilhada comigo',
                  ),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => _abrir(item),
                ),
              ),
          ],
        );
      },
    ),
  );
}
