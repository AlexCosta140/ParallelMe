import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'episodios_realidade.dart';
import 'preferencias_visuais.dart';
import 'registros_vida.dart';

part 'calendario_realidade.dart';

String _iso(DateTime data) => data.toIso8601String().split('T').first;

class LinhaTempoTela extends StatefulWidget {
  const LinhaTempoTela({
    super.key,
    required this.api,
    required this.rotaVida,
    required this.usuarioId,
    required this.editaRegistros,
    required this.inicio,
    required this.vidaNome,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String usuarioId;
  final bool editaRegistros;
  final Dados inicio;
  final String vidaNome;

  @override
  State<LinhaTempoTela> createState() => _LinhaTempoTelaState();
}

class _LinhaTempoTelaState extends State<LinhaTempoTela> {
  static const _tipos = {
    '': 'Todos',
    'historia': 'Histórias',
    'memoria': 'Memórias',
    'marco': 'Marcos',
  };
  String get _rota => '${widget.rotaVida}/linha-tempo';
  late DateTimeRange _periodo = _mesAtual();
  String _tipo = '';
  int _versao = 0;

  DateTimeRange _mesAtual() {
    final hoje = DateTime.now();
    return DateTimeRange(
      start: DateTime(hoje.year, hoje.month),
      end: DateTime(hoje.year, hoje.month + 1, 0),
    );
  }

  Future<void> _filtrar() async {
    final periodo = await showDateRangePicker(
      context: context,
      firstDate: DateTime(1),
      lastDate: DateTime(9999, 12, 31),
      initialDateRange: _periodo,
    );
    if (!mounted || periodo == null) return;
    final inicio = DateTime.utc(
      periodo.start.year,
      periodo.start.month,
      periodo.start.day,
    );
    final fim = DateTime.utc(
      periodo.end.year,
      periodo.end.month,
      periodo.end.day,
    );
    if (fim.difference(inicio).inDays >= 366) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Escolha um período de até 366 dias.')),
      );
      return;
    }
    setState(() => _periodo = periodo);
  }

  Future<void> _marco([String? id]) async {
    final alterou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) =>
            _MarcoTela(api: widget.api, rota: '$_rota/marcos', id: id),
      ),
    );
    if (mounted && alterou == true) setState(() => _versao++);
  }

  Future<void> _abrir(Dados item) async {
    if (item['tipo'] == 'marco') {
      await _marco(item['itemId'] as String);
      return;
    }
    final tipo = item['tipo'] == 'historia'
        ? TipoRegistro.historia
        : TipoRegistro.memoria;
    final alterou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => RegistroTela(
          api: widget.api,
          tipo: tipo,
          rota: "${widget.rotaVida}/${tipo.rota}/${item['itemId']}",
          edita: widget.editaRegistros,
          usuarioId: widget.usuarioId,
          categorias: lista(widget.inicio[tipo.categoriasIniciais] ?? []),
        ),
      ),
    );
    if (mounted && alterou == true) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => DefaultTabController(
    length: 2,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Linha do tempo'),
        actions: [
          IconButton(
            tooltip: 'Calendário da realidade',
            icon: const Icon(Icons.calendar_month_outlined),
            onPressed: () => Navigator.of(context).push<void>(
              MaterialPageRoute(
                builder: (_) => _CalendarioRealidade(
                  api: widget.api,
                  rota: _rota,
                  abrir: _abrir,
                ),
              ),
            ),
          ),
          IconButton(
            tooltip: 'Próximos marcos',
            icon: const Icon(Icons.upcoming_outlined),
            onPressed: () => Navigator.of(context).push<void>(
              MaterialPageRoute(
                builder: (_) => _ProximosMarcos(
                  api: widget.api,
                  rota: _rota,
                  abrir: _marco,
                ),
              ),
            ),
          ),
          IconButton(
            onPressed: () => _marco(),
            tooltip: 'Novo marco pessoal',
            icon: const Icon(Icons.add_rounded),
          ),
        ],
        bottom: const TabBar(
          tabs: [
            Tab(text: 'Registros'),
            Tab(text: 'Meus marcos'),
          ],
        ),
      ),
      body: TabBarView(
        children: [
          ListaPaginada(
            api: widget.api,
            rota:
                '$_rota?de=${_iso(_periodo.start)}&ate=${_iso(_periodo.end)}${_tipo.isEmpty ? '' : '&tipo=$_tipo'}',
            versao: _versao,
            vazia: 'Nenhum registro neste período.',
            cabecalho: [
              OutlinedButton.icon(
                onPressed: _filtrar,
                icon: const Icon(Icons.date_range_outlined),
                label: Text(
                  '${dataPreferida(context, _periodo.start)} a ${dataPreferida(context, _periodo.end)}',
                ),
              ),
              Wrap(
                spacing: 8,
                children: [
                  for (final tipo in _tipos.entries)
                    ChoiceChip(
                      label: Text(tipo.value),
                      selected: _tipo == tipo.key,
                      onSelected: (_) => setState(() => _tipo = tipo.key),
                    ),
                ],
              ),
              const SizedBox(height: 12),
            ],
            montar: (itens) => Column(
              children: [
                for (final item in itens)
                  Card(
                    child: ListTile(
                      leading: Icon(switch (item['tipo']) {
                        'historia' => Icons.auto_stories_outlined,
                        'memoria' => Icons.bookmark_outline_rounded,
                        _ => Icons.flag_outlined,
                      }, color: ciano),
                      title: Text(item['titulo'] as String),
                      subtitle: Text(
                        dataPreferida(
                          context,
                          DateTime.parse(item['dia'] as String),
                        ),
                      ),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: () => _abrir(item),
                    ),
                  ),
              ],
            ),
          ),
          ListaPaginada(
            api: widget.api,
            rota: '$_rota/marcos',
            versao: _versao,
            vazia: 'Você ainda não registrou marcos pessoais nesta realidade.',
            cabecalho: [
              Align(
                alignment: Alignment.centerLeft,
                child: FilledButton.icon(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => EpisodiosRealidadeTela(
                        api: widget.api,
                        rotaMarcos: '$_rota/marcos',
                        vidaNome: widget.vidaNome,
                      ),
                    ),
                  ),
                  icon: const Icon(Icons.movie_creation_outlined),
                  label: const Text('Criar episódio'),
                ),
              ),
              const SizedBox(height: 8),
            ],
            montar: (itens) => Column(
              children: [
                for (final item in itens)
                  Card(
                    child: ListTile(
                      leading: const Icon(Icons.flag_outlined, color: ciano),
                      title: Text(item['titulo'] as String),
                      subtitle: Text(
                        dataPreferida(
                          context,
                          DateTime.parse(item['dataMarco'] as String),
                        ),
                      ),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: () => _marco(item['marcoId'] as String),
                    ),
                  ),
              ],
            ),
          ),
        ],
      ),
    ),
  );
}

class _MarcoTela extends StatefulWidget {
  const _MarcoTela({required this.api, required this.rota, this.id});
  final ParallelMeApi api;
  final String rota;
  final String? id;

  @override
  State<_MarcoTela> createState() => _MarcoTelaState();
}

class _MarcoTelaState extends State<_MarcoTela> {
  final _form = GlobalKey<FormState>();
  final _titulo = TextEditingController();
  final _descricao = TextEditingController();
  DateTime _data = DateUtils.dateOnly(DateTime.now());
  String? _versao;
  String? _erro;
  bool _ocupado = false;
  String get _caminho =>
      widget.id == null ? widget.rota : '${widget.rota}/${widget.id}';
  late Future<void>? _dados = widget.id == null ? null : _carregar();

  Future<void> _carregar() async {
    final dados = await widget.api.obter(_caminho);
    if (!mounted) return;
    _titulo.text = dados['titulo'] as String;
    _descricao.text = dados['descricao'] as String? ?? '';
    _data = DateTime.parse(dados['dataMarco'] as String);
    _versao = dados['versao'] as String;
  }

  @override
  void dispose() {
    _titulo.dispose();
    _descricao.dispose();
    super.dispose();
  }

  Future<void> _gravar({bool excluir = false}) async {
    if (_ocupado || (!excluir && !_form.currentState!.validate())) return;
    if (excluir &&
        !await revisarAcao(
          context,
          titulo: 'Excluir marco pessoal',
          item: _titulo.text.trim(),
          efeito: 'O marco será removido da linha do tempo.',
          confirmar: 'Excluir marco',
          icone: Icons.flag_outlined,
        ))
      return;
    if (!mounted || _ocupado) return;
    if (!excluir) {
      final confirmou = await revisarAcao(
        context,
        titulo: 'Revisar marco pessoal',
        item: _titulo.text.trim(),
        efeito: 'O marco aparecerá na data escolhida na linha do tempo.',
        confirmar: 'Salvar marco',
        icone: Icons.flag_outlined,
        dados: [('Data', dataPreferida(context, _data))],
      );
      if (!confirmou || !mounted || _ocupado) return;
    }
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      if (excluir) {
        await widget.api.excluir(_caminho, versao: _versao);
      } else {
        await widget.api.gravar(widget.id == null ? 'POST' : 'PUT', _caminho, {
          'titulo': _titulo.text.trim(),
          'descricao': _descricao.text.trim(),
          'dataMarco': _iso(_data),
          if (widget.id != null) 'versao': _versao,
        });
      }
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        setState(() {
          _erro = erro is ApiFalha && erro.status == 409
              ? widget.id == null
                    ? 'Não foi possível criar o marco. O limite é de 500 por realidade.'
                    : 'O marco mudou. Reabra esta tela para obter a versão atual.'
              : erroVisivel(erro);
        });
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
          widget.id == null ? 'Novo marco pessoal' : 'Editar marco pessoal',
        ),
      ),
      body: FutureBuilder<void>(
        future: _dados,
        builder: (context, estado) {
          if (_dados != null &&
              estado.connectionState != ConnectionState.done) {
            return const Center(child: CircularProgressIndicator());
          }
          if (estado.hasError) {
            return ColunaCentral(
              children: [
                Aviso(erroVisivel(estado.error), erro: true),
                TextButton(
                  onPressed: () => setState(() => _dados = _carregar()),
                  child: const Text('Tentar novamente'),
                ),
              ],
            );
          }
          return ColunaCentral(
            largura: 720,
            children: [
              PainelCosmos(
                child: Form(
                  key: _form,
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      TextFormField(
                        controller: _titulo,
                        enabled: !_ocupado,
                        maxLength: 200,
                        decoration: const InputDecoration(labelText: 'Título'),
                        validator: (texto) =>
                            texto == null || texto.trim().isEmpty
                            ? 'Informe o título.'
                            : null,
                      ),
                      TextFormField(
                        controller: _descricao,
                        enabled: !_ocupado,
                        maxLength: 2000,
                        minLines: 2,
                        maxLines: 6,
                        decoration: const InputDecoration(
                          labelText: 'Descrição (opcional)',
                        ),
                      ),
                      OutlinedButton.icon(
                        onPressed: _ocupado
                            ? null
                            : () async {
                                final data = await showDatePicker(
                                  context: context,
                                  firstDate: DateTime(1),
                                  lastDate: DateTime(9999, 12, 31),
                                  initialDate: _data,
                                );
                                if (mounted && data != null)
                                  setState(() => _data = data);
                              },
                        icon: const Icon(Icons.event_outlined),
                        label: Text(dataPreferida(context, _data)),
                      ),
                      const SizedBox(height: 12),
                      Wrap(
                        spacing: 8,
                        children: [
                          FilledButton(
                            onPressed: _ocupado ? null : _gravar,
                            child: const Text('Salvar marco'),
                          ),
                          if (widget.id != null)
                            TextButton(
                              onPressed: _ocupado
                                  ? null
                                  : () => _gravar(excluir: true),
                              child: const Text('Excluir marco'),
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
          );
        },
      ),
    ),
  );
}
