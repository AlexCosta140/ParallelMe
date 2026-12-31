import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import '../api/uuid.dart';
import 'arquivos_realidade.dart';
import 'capa_historia.dart';
import 'cosmos.dart';
import 'finalizacao_fluxo.dart';
import 'preferencias_visuais.dart';
import 'decisoes_ui.dart';

part 'historico_registros.dart';
part 'leitura_registro.dart';
part 'registro_salvo.dart';
part 'filtros_registros.dart';
part 'categorias_registros.dart';

part 'lixeira_registros.dart';
part 'colecoes_registros.dart';
part 'biblioteca_multiverso.dart';
part 'lote_colecao.dart';
part 'itens_colecao.dart';
part 'comentarios_registros.dart';
part 'sugestoes_memoria.dart';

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

class RegistrosTela extends StatefulWidget {
  const RegistrosTela({
    super.key,
    required this.api,
    required this.tipo,
    required this.rota,
    required this.edita,
    required this.usuarioId,
    required this.categorias,
    this.gerenciaCategorias = false,
  });

  final ParallelMeApi api;
  final TipoRegistro tipo;
  final String rota;
  final bool edita;
  final String usuarioId;
  final List<Dados> categorias;
  final bool gerenciaCategorias;

  @override
  State<RegistrosTela> createState() => _RegistrosTelaState();
}

class _RegistrosTelaState extends State<RegistrosTela> {
  int _pagina = 1;
  var _filtro = const _FiltroRegistros();
  late Future<List<Dados>> _itens = _listar();

  late List<Dados> _categorias = widget.categorias;

  Future<void> _gerenciarCategorias() async {
    final caminho = '${widget.rota}/categorias';
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _CategoriasRegistroTela(
          api: widget.api,
          caminho: caminho,
          tipo: widget.tipo,
        ),
      ),
    );
    if (!mounted) return;
    try {
      final categorias = <Dados>[];
      for (var pagina = 1; pagina <= 10000 && mounted; pagina++) {
        final itens = await widget.api.listar('$caminho?pagina=$pagina');
        categorias.addAll(itens);
        if (itens.length < 30) break;
      }
      if (mounted) setState(() => _categorias = categorias);
    } catch (erro) {
      if (mounted)
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text(erroVisivel(erro))));
    }
  }

  Future<List<Dados>> _listar() => widget.api.listar(
    Uri(
      path: widget.rota,
      queryParameters: {'pagina': '$_pagina', ..._filtro.parametros},
    ).toString(),
  );

  Future<void> _filtrar() async {
    final filtro = await Navigator.of(context).push<_FiltroRegistros>(
      MaterialPageRoute(
        builder: (_) => _FiltrarRegistrosTela(
          api: widget.api,
          rota: widget.rota,
          tipo: widget.tipo,
          inicial: _filtro,
        ),
      ),
    );
    if (filtro == null || !mounted) return;
    _filtro = filtro;
    _ir(1);
  }

  void _ir(int pagina) => setState(() {
    _pagina = pagina;
    _itens = _listar();
  });

  Future<void> _abrir(Dados item) async {
    final alterou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => RegistroTela(
          api: widget.api,
          tipo: widget.tipo,
          rota: '${widget.rota}/${item[widget.tipo.chave]}',
          edita: widget.edita,
          usuarioId: widget.usuarioId,
          categorias: _categorias,
        ),
      ),
    );
    if (alterou == true && mounted) _ir(_pagina);
  }

  Future<void> _criar() async {
    final criado = await abrirNovoRegistro(
      context,
      api: widget.api,
      tipo: widget.tipo,
      rota: widget.rota,
      categorias: _categorias,
      usuarioId: widget.usuarioId,
    );
    if (criado == true && mounted) _ir(1);
  }

  Future<void> _abrirSugestoes() async {
    await Navigator.of(context).push<void>(MaterialPageRoute(
      builder: (_) => SugestoesMemoriaTela(api: widget.api, rotaMemorias: widget.rota),
    ));
    if (mounted) _ir(1);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      actions: [
        IconButton(
          tooltip: 'Filtrar ${widget.tipo.plural}',
          icon: const Icon(Icons.filter_list_rounded),
          onPressed: _filtrar,
        ),
        if (widget.gerenciaCategorias)
          IconButton(
            tooltip: 'Gerenciar categorias',
            icon: const Icon(Icons.category_outlined),
            onPressed: _gerenciarCategorias,
          ),
      ],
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
          if (widget.tipo == TipoRegistro.memoria && widget.edita)
            Align(
              alignment: Alignment.centerLeft,
              child: OutlinedButton.icon(
                onPressed: _abrirSugestoes,
                icon: const Icon(Icons.auto_awesome_outlined),
                label: const Text('Sugestões de memória'),
              ),
            ),
          if (_filtro.parametros.isNotEmpty)
            Align(
              alignment: Alignment.centerLeft,
              child: InputChip(
                label: const Text('Filtros aplicados'),
                onPressed: _filtrar,
                deleteButtonTooltipMessage: 'Limpar filtros',
                onDeleted: () {
                  _filtro = const _FiltroRegistros();
                  _ir(1);
                },
              ),
            ),
          const SizedBox(height: 14),
          if (itens.isEmpty)
            Aviso(
              _pagina == 1
                  ? _filtro.parametros.isEmpty
                        ? 'Ainda não há ${widget.tipo.plural} nesta realidade.'
                        : 'Nenhum registro corresponde aos filtros.'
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

class RegistroTela extends StatefulWidget {
  const RegistroTela({
    super.key,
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
  State<RegistroTela> createState() => _RegistroTelaState();
}

class _RegistroTelaState extends State<RegistroTela> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);

  int _versaoCapa = 0;

  Future<void> _abrirArquivos() async {
    final segmentos = Uri.parse(widget.rota).pathSegments;
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => ArquivosRealidadeTela(
          api: widget.api,
          rotaVida: segmentos.take(3).join('/'),
          historiaId: segmentos.last,
          gerenciaAnexos: widget.edita,
        ),
      ),
    );
    if (mounted) setState(() => _versaoCapa++);
  }

  Future<void> _gerenciarCapa() async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => GerenciarCapaHistoriaTela(
          api: widget.api,
          rotaHistoria: widget.rota,
        ),
      ),
    );
    if (mounted) setState(() => _versaoCapa++);
  }

  Future<void> _historico() async {
    final restaurou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _HistoricoRegistro(
          api: widget.api,
          rota: widget.rota,
          tipo: widget.tipo,
          edita: widget.edita,
          usuarioId: widget.usuarioId,
          categorias: widget.categorias,
        ),
      ),
    );
    if (mounted && restaurou == true) Navigator.of(context).pop(true);
  }

  Future<void> _excluirRegistro(Dados item) async {
    if (!await revisarAcao(
          context,
          titulo: 'Mover para a lixeira',
          item: item['titulo'] as String,
          efeito: 'O registro sai da lista da realidade. '
              'A lixeira mostra o prazo para recuperar o conteúdo.',
          confirmar: 'Mover para lixeira',
          icone: Icons.delete_outline_rounded,
          dados: [
            ('Tipo', widget.tipo.nome),
            ('Visibilidade', item['visibilidade'] == 2 ? 'Privada' : 'Compartilhada'),
            if (item['dataAcontecimento'] case final String dia)
              ('Data do acontecimento', prazoFormatado(context, dia)),
          ],
        ) ||
        !mounted)
      return;
    try {
      await widget.api.excluir(
        widget.rota,
        versao: item['versaoRegistro'] as String,
      );
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text(erroVisivel(erro))));
    }
  }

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
    appBar: AppBar(
      title: Text(widget.tipo.nome),
      actions: [
        IconButton(
          tooltip: 'Histórico de versões',
          icon: const Icon(Icons.history_rounded),
          onPressed: _historico,
        ),
        if (widget.tipo == TipoRegistro.historia)
          IconButton(
            tooltip: 'Arquivos desta história',
            icon: const Icon(Icons.folder_open_rounded),
            onPressed: _abrirArquivos,
          ),
        if (widget.tipo == TipoRegistro.historia && widget.edita)
          IconButton(
            tooltip: 'Gerenciar capa da história',
            icon: const Icon(Icons.photo_outlined),
            onPressed: _gerenciarCapa,
          ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.obter(widget.rota)),
      montar: (item) => ColunaCentral(
        largura: 760,
        children: [
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              OutlinedButton.icon(
                onPressed: () => Navigator.of(context).push<void>(
                  MaterialPageRoute(
                    builder: (_) => _LeituraRegistroTela(
                      tipo: widget.tipo,
                      item: item,
                    ),
                  ),
                ),
                icon: const Icon(Icons.menu_book_outlined),
                label: const Text('Modo leitura'),
              ),
              if (item['visibilidade'] == 1)
                OutlinedButton(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _ComentariosTela(
                        api: widget.api,
                        rota: '${widget.rota}/comentarios',
                        usuario: widget.usuarioId,
                      ),
                    ),
                  ),
                  child: const Text('Comentários'),
                ),
              OutlinedButton(
                onPressed: () => Navigator.of(context).push<void>(
                  MaterialPageRoute(
                    builder: (_) => _ColecoesDoRegistro(
                      api: widget.api,
                      rotaRegistro: widget.rota,
                      tipo: widget.tipo,
                    ),
                  ),
                ),
                child: const Text('Minhas coleções'),
              ),
              if (widget.edita &&
                  item['criadoPorUsuarioId'] == widget.usuarioId)
                TextButton(
                  onPressed: () => _excluirRegistro(item),
                  child: const Text('Mover para lixeira'),
                ),
            ],
          ),
          if (widget.tipo == TipoRegistro.historia)
            CapaHistoria(
              key: ValueKey(_versaoCapa),
              api: widget.api,
              rotaHistoria: widget.rota,
            ),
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
    dataPreferida(context, data);

Future<bool?> abrirNovoRegistro(
  BuildContext context, {
  required ParallelMeApi api,
  required TipoRegistro tipo,
  required String rota,
  required List<Dados> categorias,
  required String usuarioId,
}) => Navigator.of(context).push<bool>(
  MaterialPageRoute(
    builder: (_) => _EditorRegistro(
      api: api,
      tipo: tipo,
      rota: rota,
      categorias: categorias,
      usuarioId: usuarioId,
    ),
  ),
);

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
    final novo = widget.existente == null;
    final eraPrivada = widget.existente?['visibilidade'] == 2;
    if (novo || eraPrivada != _privada) {
      final confirmou = await revisarAcao(
        context,
        titulo: _historia
            ? 'Revisar visibilidade da história'
            : 'Revisar visibilidade da memória',
        item: _titulo.text.trim(),
        efeito: _privada ? 'O conteúdo ficará disponível para seu autor.' : 'Os participantes com acesso à realidade poderão consultar o conteúdo.',
        confirmar: 'Salvar registro',
        icone: _privada ? Icons.lock_outline : Icons.people_outline,
        dados: [
          if (!novo)
            ('Visibilidade atual', eraPrivada ? 'Privada' : 'Compartilhada'),
          ('Visibilidade ao salvar', _privada ? 'Privada' : 'Compartilhada'),
          if (classificacoesNarrativas[_classificacao] case final String classe)
            ('Classificação', classe),
        ],
      );
      if (!confirmou || !mounted || _salvando) return;
    }
    setState(() {
      _salvando = true;
      _erro = null;
    });
    final atual = widget.existente;
    final titulo = _titulo.text.trim();
    Object? resposta;
    try {
      resposta = await widget.api.gravar(atual == null ? 'POST' : 'PUT', widget.rota, {
        'titulo': titulo,
        'conteudo': _conteudo.text.trim(),
        widget.tipo.campoCategoria: _categoria,
        'privada': _privada,
        'classificacao': _classificacao,
        if (_historia)
          'dataAcontecimento': _data == null ? null : diaIso(_data!),
        if (!_historia) 'importancia': _importancia,
        if (atual != null) 'versaoRegistro': atual['versaoRegistro'],
      });
    } catch (erro) {
      if (mounted) {
        setState(() {
          _salvando = false;
          _erro = erro is ApiFalha && erro.status == 409
              ? 'O registro ou a categoria mudou. Copie suas alterações e reabra o registro para conferir a versão atual.'
              : erroVisivel(erro);
        });
      }
      return;
    }
    if (!mounted) return;

    final id = resposta is Dados ? resposta[widget.tipo.chave] : null;
    if (atual == null && id is String && id.isNotEmpty) {
      await Navigator.of(context).push<void>(
        MaterialPageRoute(
          builder: (_) => _RegistroSalvoTela(
            tipo: widget.tipo,
            titulo: titulo,
            privada: _privada,
            abrirRegistro: (context) => Navigator.of(context).push<bool>(
              MaterialPageRoute(
                builder: (_) => RegistroTela(
                  api: widget.api,
                  tipo: widget.tipo,
                  rota: '${widget.rota}/${Uri.encodeComponent(id)}',
                  edita: true,
                  usuarioId: widget.usuarioId,
                  categorias: widget.categorias,
                ),
              ),
            ),
          ),
        ),
      );
    }
    if (mounted) Navigator.of(context).pop(true);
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
