import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../api/parallelme_api.dart';
import '../api/uuid.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

class EtapasMissaoTela extends StatefulWidget {
  const EtapasMissaoTela({
    super.key,
    required this.api,
    required this.rota,
    required this.edita,
    this.concluidas,
  });

  final ParallelMeApi api;
  final String rota;
  final bool edita;
  final bool? concluidas;

  @override
  State<EtapasMissaoTela> createState() => _EtapasMissaoTelaState();
}

class _EtapasMissaoTelaState extends State<EtapasMissaoTela> {
  bool _ocupada = false;
  int _versao = 0;
  String? _erro;

  Future<void> _editar([Dados? item]) async {
    final alterada = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) =>
            _EditorEtapa(api: widget.api, rota: widget.rota, etapa: item),
      ),
    );
    if (alterada == true && mounted) setState(() => _versao++);
  }

  Future<void> _detalhar(Dados item) async {
    final id = item['etapaId'] as String;
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _DetalheEtapa(
          api: widget.api,
          rotaEtapas: widget.rota,
          id: id,
          edita: widget.edita,
        ),
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  Future<void> _gravar(Future<Object?> Function() acao) async {
    if (_ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await acao();
      if (mounted) setState(() => _versao++);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupada = false);
    }
  }

  Future<void> _remover(Dados etapa) async {
    if (_ocupada) return;
    if (!await revisarAcao(
          context,
          titulo: 'Remover etapa',
          item: etapa['titulo'] as String,
          efeito: 'A etapa será removida e deixará de entrar no progresso da missão.',
          confirmar: 'Remover etapa',
          icone: Icons.remove_circle_outline_rounded,
          dados: [
            ('Situação', etapa['concluidaEm'] == null ? 'Pendente' : 'Concluída'),
            if (etapa['prazo'] case final String dia)
              ('Prazo', prazoFormatado(context, dia)),
          ],
        ) ||
        !mounted)
      return;
    await _gravar(
      () => widget.api.excluir(
        '${widget.rota}/${etapa['etapaId']}',
        versao: etapa['versaoRegistro'] as String,
      ),
    );
  }

  Future<void> _marcar(Dados etapa, bool concluida) async {
    if (_ocupada) return;
    final acao = concluida ? 'Concluir etapa' : 'Reabrir etapa';
    final confirmou = await revisarAcao(
      context,
      titulo: acao,
      item: etapa['titulo'] as String,
      efeito: concluida
          ? 'A etapa passará para a lista de ações concluídas da missão.'
          : 'A etapa voltará para as ações pendentes da missão.',
      confirmar: acao,
      icone: Icons.checklist_rounded,
    );
    if (!confirmou || !mounted || _ocupada) return;
    await _gravar(
      () => widget.api.gravar(
        'PUT',
        '${widget.rota}/${etapa['etapaId']}/conclusao',
        {'concluida': concluida, 'versaoRegistro': etapa['versaoRegistro']},
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(switch (widget.concluidas) {
        true => 'Etapas concluídas',
        false => 'Etapas pendentes',
        null => 'Etapas da missão',
      }),
      actions: [
        IconButton(
          tooltip: 'Atualizar etapas',
          icon: const Icon(Icons.refresh_rounded),
          onPressed: _ocupada
              ? null
              : () => setState(() {
                  _versao++;
                  _erro = null;
                }),
        ),
      ],
    ),
    body: ListaPaginada(
      api: widget.api,
      rota: switch (widget.concluidas) {
        final bool concluida => Uri(
          path: widget.rota,
          queryParameters: {'concluida': '$concluida'},
        ).toString(),
        _ => widget.rota,
      },
      versao: _versao,
      vazia: switch (widget.concluidas) {
        true => 'Nenhuma etapa concluída.',
        false => 'Nenhuma etapa pendente.',
        null => 'Esta missão ainda não tem etapas.',
      },
      cabecalho: [
        if (widget.edita && widget.concluidas != true) ...[
          Align(
            alignment: Alignment.centerLeft,
            child: FilledButton.icon(
              onPressed: _ocupada ? null : () => _editar(),
              icon: const Icon(Icons.add_rounded),
              label: const Text('Nova etapa'),
            ),
          ),
          const SizedBox(height: 14),
        ],
        if (_erro != null) ...[
          Aviso(_erro!, erro: true),
          const SizedBox(height: 14),
        ],
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: Card(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    CheckboxListTile(
                      controlAffinity: ListTileControlAffinity.leading,
                      title: Text(item['titulo'] as String),
                      value: item['concluidaEm'] != null,
                      subtitle: item['prazo'] is String
                          ? Text(
                              'Prazo ${prazoFormatado(context, item['prazo'] as String)}',
                            )
                          : null,
                      activeColor: verdeMissao,
                      onChanged: !_ocupada && widget.edita
                          ? (sim) => _marcar(item, sim == true)
                          : null,
                    ),
                    Padding(
                      padding: const EdgeInsets.fromLTRB(12, 0, 12, 6),
                      child: Wrap(
                        spacing: 8,
                        children: [
                          TextButton(
                            onPressed: _ocupada ? null : () => _detalhar(item),
                            child: const Text('Ver etapa'),
                          ),
                          if (widget.edita) ...[
                            TextButton(
                              onPressed: _ocupada ? null : () => _editar(item),
                              child: const Text('Editar'),
                            ),
                            TextButton(
                              onPressed: _ocupada ? null : () => _remover(item),
                              child: const Text('Remover'),
                            ),
                          ],
                        ],
                      ),
                    ),
                  ],
                ),
              ),
            ),
        ],
      ),
    ),
  );
}

class _DetalheEtapa extends StatefulWidget {
  const _DetalheEtapa({
    required this.api,
    required this.rotaEtapas,
    required this.id,
    required this.edita,
  });

  final ParallelMeApi api;
  final String rotaEtapas;
  final String id;
  final bool edita;

  @override
  State<_DetalheEtapa> createState() => _DetalheEtapaState();
}

class _DetalheEtapaState extends State<_DetalheEtapa> {
  String get _rota => '${widget.rotaEtapas}/${Uri.encodeComponent(widget.id)}';
  late Future<Dados> _dados = widget.api.obter(_rota);

  void _atualizar() => setState(() => _dados = widget.api.obter(_rota));

  Future<void> _editar(Dados etapa) async {
    final mudou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _EditorEtapa(
          api: widget.api,
          rota: widget.rotaEtapas,
          etapa: etapa,
        ),
      ),
    );
    if (mudou == true && mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Detalhes da etapa')),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (etapa) => ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  etapa['titulo'] as String,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 8),
                Chip(
                  label: Text(
                    etapa['concluidaEm'] == null ? 'Pendente' : 'Concluída',
                  ),
                ),
                const SizedBox(height: 8),
                Text(switch (etapa['prazo']) {
                  final String dia => 'Prazo: ${prazoFormatado(context, dia)}',
                  _ => 'Sem prazo definido',
                }),
                if (etapa['criadaEm'] case final String criada)
                  Text('Criada em ${horarioFormatado(context, criada)}'),
                if (etapa['concluidaEm'] case final String concluida)
                  Text('Concluída em ${horarioFormatado(context, concluida)}'),
              ],
            ),
          ),
          if (widget.edita) ...[
            const SizedBox(height: 12),
            FilledButton.tonalIcon(
              onPressed: () => _editar(etapa),
              icon: const Icon(Icons.edit_outlined),
              label: const Text('Editar etapa'),
            ),
          ],
        ],
      ),
    ),
  );
}

class _EditorEtapa extends StatefulWidget {
  const _EditorEtapa({required this.api, required this.rota, this.etapa});
  final ParallelMeApi api;
  final String rota;
  final Dados? etapa;

  @override
  State<_EditorEtapa> createState() => _EditorEtapaState();
}

class _EditorEtapaState extends State<_EditorEtapa> {
  final _form = GlobalKey<FormState>();
  late final _id = widget.etapa?['etapaId'] as String? ?? novoUuid();
  late final _titulo = TextEditingController(
    text: widget.etapa?['titulo'] as String?,
  );
  late final _ordem = TextEditingController(
    text: '${widget.etapa?['ordem'] ?? 100}',
  );
  late DateTime? _prazo = DateTime.tryParse(
    widget.etapa?['prazo'] as String? ?? '',
  );
  bool _ocupada = false;
  String? _erro;

  @override
  void dispose() {
    _titulo.dispose();
    _ordem.dispose();
    super.dispose();
  }

  Future<void> _salvar() async {
    if (_ocupada || !_form.currentState!.validate()) return;
    final titulo = _titulo.text.trim();
    final ordem = int.parse(_ordem.text);
    final prazo = _prazo;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar etapa da missão',
      item: titulo,
      efeito: 'A etapa aparecerá na lista de ações da missão.',
      confirmar: 'Salvar etapa',
      icone: Icons.checklist_rounded,
      dados: [
        ('Posição', ordem.toString()),
        if (prazo != null) ('Prazo', prazoFormatado(context, diaIso(prazo))),
      ],
    );
    if (!confirmou || !mounted || _ocupada) return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      final criar = widget.etapa == null;
      await widget.api.gravar(
        criar ? 'POST' : 'PUT',
        criar ? widget.rota : '${widget.rota}/$_id',
        {
          if (criar) 'etapaId': _id,
          'titulo': titulo,
          'ordem': ordem,
          'prazo': prazo == null ? null : diaIso(prazo),
          if (!criar) 'versaoRegistro': widget.etapa!['versaoRegistro'],
        },
      );
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupada = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(widget.etapa == null ? 'Nova etapa' : 'Editar etapa'),
    ),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 680,
        children: [
          TextFormField(
            controller: _titulo,
            maxLength: 200,
            enabled: !_ocupada,
            validator: obrigatorio,
            decoration: const InputDecoration(labelText: 'Título da etapa'),
          ),
          const SizedBox(height: 12),
          TextFormField(
            controller: _ordem,
            enabled: !_ocupada,
            keyboardType: TextInputType.number,
            inputFormatters: [FilteringTextInputFormatter.digitsOnly],
            maxLength: 5,
            validator: (valor) {
              final numero = int.tryParse(valor ?? '');
              return numero != null && numero >= 0 && numero <= 10000
                  ? null
                  : 'Use um número entre 0 e 10.000.';
            },
            decoration: const InputDecoration(
              labelText: 'Ordem',
              helperText: 'Números menores aparecem primeiro.',
            ),
          ),
          const SizedBox(height: 12),
          PrazoCampo(
            valor: _prazo,
            alterar: _ocupada
                ? null
                : (valor) => setState(() => _prazo = valor),
          ),
          const SizedBox(height: 16),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
          AcaoPrincipal('Salvar etapa', ocupado: _ocupada, acao: _salvar),
        ],
      ),
    ),
  );
}
