import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'bifurcacoes.dart';
import 'conversas.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'participantes.dart';

enum TipoRegistro {
  historia(
    'histórias',
    'História',
    'historias',
    'historiaId',
    'categoriaHistoriaId',
    'primeiraPaginaCategoriasHistorias',
    Icons.auto_stories_outlined,
  ),
  memoria(
    'memórias',
    'Memória',
    'memorias',
    'memoriaId',
    'categoriaId',
    'primeiraPaginaCategoriasMemorias',
    Icons.psychology_alt_outlined,
  );

  const TipoRegistro(
    this.plural,
    this.nome,
    this.rota,
    this.chave,
    this.campoCategoria,
    this.categoriasIniciais,
    this.icone,
  );

  final String plural;
  final String nome;
  final String rota;
  final String chave;
  final String campoCategoria;
  final String categoriasIniciais;
  final IconData icone;
}

class RealidadeTela extends StatefulWidget {
  const RealidadeTela({
    super.key,
    required this.api,
    required this.vidaId,
    required this.usuarioId,
  });

  final ParallelMeApi api;
  final String vidaId;
  final String usuarioId;

  @override
  State<RealidadeTela> createState() => _RealidadeTelaState();
}

class _RealidadeTelaState extends State<RealidadeTela> {
  late Future<Dados> _inicio = _carregar();
  Future<Dados> _carregar() =>
      widget.api.obter('api/vidas/${widget.vidaId}/inicio');

  Future<void> _participantes(Dados vida) async {
    final saiu = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => ParticipantesTela(
          api: widget.api,
          rotaVida: 'api/vidas/${widget.vidaId}',
          vidaNome: vida['nome'] as String,
          ativa: vida['statusVida'] == 1,
        ),
      ),
    );
    if (!mounted) return;
    if (saiu == true) {
      Navigator.of(context).pop();
    } else {
      setState(() => _inicio = _carregar());
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Realidade')),
    body: Leitura(
      futuro: _inicio,
      recarregar: () => setState(() => _inicio = _carregar()),
      montar: (dados) {
        final vida = objeto(dados['vida']);
        final ativa = vida['statusVida'] == 1;
        final edita = ativa && (vida['meuPapel'] == 1 || vida['meuPapel'] == 2);
        final descricao = vida['descricao'] as String?;
        return ColunaCentral(
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Icon(Icons.all_inclusive_rounded, color: ciano, size: 36),
                  const SizedBox(height: 16),
                  Text(
                    vida['nome'] as String,
                    style: Theme.of(context).textTheme.headlineMedium,
                  ),
                  if (descricao != null && descricao.isNotEmpty) ...[
                    const SizedBox(height: 12),
                    Text(descricao),
                  ],
                  const SizedBox(height: 10),
                  Text(
                    vida['souProprietario'] == true
                        ? 'Minha realidade'
                        : 'Realidade compartilhada',
                    style: const TextStyle(color: mutado),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 20),
            Padding(
              padding: const EdgeInsets.only(bottom: 14),
              child: Card(
                child: ListTile(
                  contentPadding: const EdgeInsets.symmetric(
                    horizontal: 24,
                    vertical: 12,
                  ),
                  leading: const Icon(Icons.groups_outlined, color: ciano),
                  title: const Text('Participantes'),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => _participantes(vida),
                ),
              ),
            ),
            if (!ativa)
              const Aviso('Esta realidade está inativa.')
            else ...[
              for (final tipo in TipoRegistro.values)
                Padding(
                  padding: const EdgeInsets.only(bottom: 14),
                  child: Card(
                    child: ListTile(
                      contentPadding: const EdgeInsets.symmetric(
                        horizontal: 24,
                        vertical: 12,
                      ),
                      leading: Icon(
                        tipo.icone,
                        color: tipo == TipoRegistro.historia ? ciano : violeta,
                      ),
                      title: Text(
                        tipo == TipoRegistro.historia
                            ? 'Histórias'
                            : 'Memórias',
                      ),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: () => Navigator.of(context).push(
                        MaterialPageRoute<void>(
                          builder: (_) => _RegistrosTela(
                            api: widget.api,
                            tipo: tipo,
                            rota: 'api/vidas/${widget.vidaId}/${tipo.rota}',
                            usuarioId: widget.usuarioId,
                            edita: edita,
                            categorias: lista(
                              dados[tipo.categoriasIniciais] ?? [],
                            ),
                          ),
                        ),
                      ),
                    ),
                  ),
                ),
              Padding(
                padding: const EdgeInsets.only(bottom: 14),
                child: Card(
                  child: ListTile(
                    contentPadding: const EdgeInsets.symmetric(
                      horizontal: 24,
                      vertical: 12,
                    ),
                    leading: const Icon(Icons.forum_outlined, color: violeta),
                    title: const Text('Conversas com IA'),
                    trailing: const Icon(Icons.chevron_right_rounded),
                    onTap: () => Navigator.of(context).push<void>(
                      MaterialPageRoute(
                        builder: (_) => ConversasTela(
                          api: widget.api,
                          vidaId: widget.vidaId,
                          vidaNome: vida['nome'] as String,
                          usuarioId: widget.usuarioId,
                          edita: edita,
                        ),
                      ),
                    ),
                  ),
                ),
              ),
              Card(
                child: ListTile(
                  contentPadding: const EdgeInsets.symmetric(
                    horizontal: 24,
                    vertical: 12,
                  ),
                  leading: const Icon(Icons.alt_route_rounded, color: ciano),
                  title: const Text('Bifurcações'),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => BifurcacoesTela(
                        api: widget.api,
                        vidaId: widget.vidaId,
                        vidaNome: vida['nome'] as String,
                        edita: edita,
                      ),
                    ),
                  ),
                ),
              ),
            ],
          ],
        );
      },
    ),
  );
}

class _RegistrosTela extends StatefulWidget {
  const _RegistrosTela({
    required this.api,
    required this.tipo,
    required this.rota,
    required this.edita,
    required this.usuarioId,
    required this.categorias,
  });

  final ParallelMeApi api;
  final TipoRegistro tipo;
  final String rota;
  final bool edita;
  final String usuarioId;
  final List<Dados> categorias;

  @override
  State<_RegistrosTela> createState() => _RegistrosTelaState();
}

class _RegistrosTelaState extends State<_RegistrosTela> {
  int _pagina = 1;
  late Future<List<Dados>> _itens = _listar();

  Future<List<Dados>> _listar() =>
      widget.api.listar('${widget.rota}?pagina=$_pagina');

  void _ir(int pagina) => setState(() {
    _pagina = pagina;
    _itens = _listar();
  });

  Future<void> _abrir(Dados item) async {
    final alterou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _RegistroTela(
          api: widget.api,
          tipo: widget.tipo,
          rota: '${widget.rota}/${item[widget.tipo.chave]}',
          edita: widget.edita,
          usuarioId: widget.usuarioId,
          categorias: widget.categorias,
        ),
      ),
    );
    if (alterou == true && mounted) _ir(_pagina);
  }

  Future<void> _criar() async {
    final criado = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _EditorRegistro(
          api: widget.api,
          tipo: widget.tipo,
          rota: widget.rota,
          categorias: widget.categorias,
          usuarioId: widget.usuarioId,
        ),
      ),
    );
    if (criado == true && mounted) _ir(1);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(
        widget.tipo == TipoRegistro.historia ? 'Histórias' : 'Memórias',
      ),
    ),
    body: Leitura(
      futuro: _itens,
      recarregar: () => _ir(_pagina),
      montar: (itens) => ColunaCentral(
        children: [
          if (widget.edita)
            Align(
              alignment: Alignment.centerRight,
              child: FilledButton.icon(
                onPressed: _criar,
                icon: const Icon(Icons.add_rounded),
                label: Text('Nova ${widget.tipo.nome.toLowerCase()}'),
              ),
            ),
          const SizedBox(height: 14),
          if (itens.isEmpty)
            Aviso(
              _pagina == 1
                  ? 'Ainda não há ${widget.tipo.plural} nesta realidade.'
                  : 'Não há mais ${widget.tipo.plural} para exibir.',
            ),
          for (final item in itens)
            Padding(
              padding: const EdgeInsets.only(bottom: 12),
              child: Card(
                child: ListTile(
                  contentPadding: const EdgeInsets.symmetric(
                    horizontal: 20,
                    vertical: 12,
                  ),
                  leading: Icon(widget.tipo.icone, color: ciano),
                  title: Text(item['titulo'] as String),
                  subtitle: Text(
                    item['conteudo'] as String,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                  ),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => _abrir(item),
                ),
              ),
            ),
          if (_pagina > 1 || itens.length >= 20)
            Paginacao(
              pagina: _pagina,
              temProxima: _pagina < 10000 && itens.length >= 20,
              ir: _ir,
            ),
        ],
      ),
    ),
  );
}

class _RegistroTela extends StatefulWidget {
  const _RegistroTela({
    required this.api,
    required this.tipo,
    required this.rota,
    required this.edita,
    required this.usuarioId,
    required this.categorias,
  });

  final ParallelMeApi api;
  final TipoRegistro tipo;
  final String rota;
  final bool edita;
  final String usuarioId;
  final List<Dados> categorias;

  @override
  State<_RegistroTela> createState() => _RegistroTelaState();
}

class _RegistroTelaState extends State<_RegistroTela> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);

  Future<void> _editar(Dados dados) async {
    final alterou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _EditorRegistro(
          api: widget.api,
          tipo: widget.tipo,
          rota: widget.rota,
          categorias: widget.categorias,
          usuarioId: widget.usuarioId,
          existente: dados,
        ),
      ),
    );
    if (alterou == true && mounted) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(widget.tipo.nome)),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.obter(widget.rota)),
      montar: (item) => ColunaCentral(
        largura: 760,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    Chip(
                      label: Text(
                        item['visibilidade'] == 2 ? 'Privada' : 'Compartilhada',
                      ),
                    ),
                    if (classificacoesNarrativas[item['classificacao']]
                        case final String texto)
                      Chip(label: Text(texto)),
                    if (item['dataAcontecimento'] case final String data)
                      Chip(
                        label: Text(_dataCurta(context, DateTime.parse(data))),
                      ),
                  ],
                ),
                const SizedBox(height: 16),
                Text(
                  item['titulo'] as String,
                  style: Theme.of(context).textTheme.headlineMedium,
                ),
                const SizedBox(height: 18),
                SelectableText(item['conteudo'] as String),
                if (widget.edita) ...[
                  const SizedBox(height: 22),
                  OutlinedButton.icon(
                    onPressed: () => _editar(item),
                    icon: const Icon(Icons.edit_outlined),
                    label: const Text('Editar'),
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    ),
  );
}

String _dataCurta(BuildContext context, DateTime data) =>
    MaterialLocalizations.of(context).formatCompactDate(data);

class _EditorRegistro extends StatefulWidget {
  const _EditorRegistro({
    required this.api,
    required this.tipo,
    required this.rota,
    required this.categorias,
    required this.usuarioId,
    this.existente,
  });

  final ParallelMeApi api;
  final TipoRegistro tipo;
  final String rota;
  final List<Dados> categorias;
  final String usuarioId;
  final Dados? existente;

  @override
  State<_EditorRegistro> createState() => _EditorRegistroState();
}

class _EditorRegistroState extends State<_EditorRegistro> {
  final _form = GlobalKey<FormState>();
  late final _titulo = TextEditingController(
    text: widget.existente?['titulo'] as String?,
  );
  late final _conteudo = TextEditingController(
    text: widget.existente?['conteudo'] as String?,
  );
  late String? _categoria =
      widget.existente?[widget.tipo.campoCategoria] as String?;
  late bool _privada = widget.existente?['visibilidade'] == 2;
  late int? _classificacao = widget.existente?['classificacao'] as int?;
  late int _importancia = widget.existente?['importancia'] as int? ?? 2;
  late DateTime? _data = DateTime.tryParse(
    widget.existente?['dataAcontecimento'] as String? ?? '',
  );
  bool _salvando = false;
  String? _erro;

  bool get _historia => widget.tipo == TipoRegistro.historia;

  @override
  void dispose() {
    _titulo.dispose();
    _conteudo.dispose();
    super.dispose();
  }

  Future<void> _escolherData() async {
    final data = await showDatePicker(
      context: context,
      initialDate: _data ?? DateTime.now(),
      firstDate: DateTime(1),
      lastDate: DateTime(9999, 12, 31),
    );
    if (data != null && mounted) setState(() => _data = data);
  }

  Future<void> _salvar() async {
    if (_salvando || !_form.currentState!.validate()) return;
    setState(() {
      _salvando = true;
      _erro = null;
    });
    try {
      final atual = widget.existente;
      await widget.api.gravar(atual == null ? 'POST' : 'PUT', widget.rota, {
        'titulo': _titulo.text.trim(),
        'conteudo': _conteudo.text.trim(),
        widget.tipo.campoCategoria: _categoria,
        'privada': _privada,
        'classificacao': _classificacao,
        if (_historia)
          'dataAcontecimento': _data == null ? null : diaIso(_data!),
        if (!_historia) 'importancia': _importancia,
        if (atual != null) 'versaoRegistro': atual['versaoRegistro'],
      });
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        setState(() {
          _salvando = false;
          _erro = erro is ApiFalha && erro.status == 409
              ? 'O registro ou a categoria mudou. Copie suas alterações e reabra o registro para conferir a versão atual.'
              : erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) {
    final podeMudarVisibilidade =
        widget.existente == null ||
        widget.existente!['criadoPorUsuarioId'] == widget.usuarioId;
    final categoriaAnterior = _categoria;
    final categoriaForaDaLista =
        categoriaAnterior != null &&
        !widget.categorias.any((c) => c['categoriaId'] == categoriaAnterior);
    return Scaffold(
      appBar: AppBar(
        title: Text(
          widget.existente == null
              ? 'Nova ${widget.tipo.nome.toLowerCase()}'
              : 'Editar ${widget.tipo.nome.toLowerCase()}',
        ),
      ),
      body: Form(
        key: _form,
        child: ColunaCentral(
          largura: 760,
          children: [
            if (_erro != null) ...[
              Aviso(_erro!, erro: true),
              const SizedBox(height: 14),
            ],
            TextFormField(
              controller: _titulo,
              maxLength: 200,
              validator: obrigatorio,
              decoration: const InputDecoration(labelText: 'Título'),
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _conteudo,
              minLines: 5,
              maxLines: 14,
              maxLength: 50000,
              validator: obrigatorio,
              decoration: const InputDecoration(labelText: 'Conteúdo'),
            ),
            const SizedBox(height: 12),
            DropdownButtonFormField<String>(
              initialValue: _categoria ?? '',
              isExpanded: true,
              decoration: const InputDecoration(labelText: 'Categoria'),
              items: [
                const DropdownMenuItem(value: '', child: Text('Sem categoria')),
                if (categoriaForaDaLista)
                  DropdownMenuItem(
                    value: categoriaAnterior,
                    child: const Text('Categoria atual'),
                  ),
                for (final c in widget.categorias)
                  DropdownMenuItem(
                    value: c['categoriaId'] as String,
                    child: Text(c['nome'] as String),
                  ),
              ],
              onChanged: _salvando
                  ? null
                  : (selecionada) => setState(() {
                      _categoria = selecionada == '' ? null : selecionada;
                    }),
            ),
            const SizedBox(height: 12),
            DropdownButtonFormField<int>(
              initialValue: _classificacao,
              isExpanded: true,
              decoration: const InputDecoration(labelText: 'Classificação'),
              validator: (valor) =>
                  valor == null ? 'Escolha uma classificação.' : null,
              items: [
                for (final c in classificacoesNarrativas.entries)
                  DropdownMenuItem(value: c.key, child: Text(c.value)),
              ],
              onChanged: _salvando ? null : (valor) => _classificacao = valor,
            ),
            const SizedBox(height: 12),
            if (_historia)
              ListTile(
                title: Text(
                  _data == null
                      ? 'Data do acontecimento (opcional)'
                      : _dataCurta(context, _data!),
                ),
                leading: const Icon(Icons.event_outlined),
                onTap: _salvando ? null : _escolherData,
                trailing: _data == null || _salvando
                    ? null
                    : IconButton(
                        tooltip: 'Remover data',
                        onPressed: () => setState(() => _data = null),
                        icon: const Icon(Icons.close_rounded),
                      ),
              )
            else
              DropdownButtonFormField<int>(
                initialValue: _importancia,
                decoration: const InputDecoration(labelText: 'Importância'),
                items: const [
                  DropdownMenuItem(value: 1, child: Text('Baixa')),
                  DropdownMenuItem(value: 2, child: Text('Média')),
                  DropdownMenuItem(value: 3, child: Text('Alta')),
                ],
                onChanged: _salvando
                    ? null
                    : (valor) => _importancia = valor ?? 2,
              ),
            SwitchListTile(
              title: const Text('Privada'),
              subtitle: Text(
                podeMudarVisibilidade
                    ? 'Apenas você poderá visualizar este registro.'
                    : 'A visibilidade é definida pelo autor.',
              ),
              value: _privada,
              onChanged: !_salvando && podeMudarVisibilidade
                  ? (value) => setState(() => _privada = value)
                  : null,
            ),
            const SizedBox(height: 18),
            AcaoPrincipal('Salvar', ocupado: _salvando, acao: _salvar),
          ],
        ),
      ),
    );
  }
}
