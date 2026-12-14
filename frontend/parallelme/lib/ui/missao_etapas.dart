import 'dart:math';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

class EtapasMissaoTela extends StatefulWidget {
  const EtapasMissaoTela({
    super.key,
    required this.api,
    required this.rota,
    required this.edita,
  });

  final ParallelMeApi api;
  final String rota;
  final bool edita;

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
    if (!await confirmarAcao(
          context,
          'Remover etapa?',
          '“${etapa['titulo']}” será removida desta missão.',
          'Remover',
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

  Future<void> _marcar(Dados etapa, bool concluida) => _gravar(
    () => widget.api.gravar(
      'PUT',
      '${widget.rota}/${etapa['etapaId']}/conclusao',
      {'concluida': concluida, 'versaoRegistro': etapa['versaoRegistro']},
    ),
  );

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Etapas da missão'),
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
    body: ListaDecisoes(
      api: widget.api,
      rota: widget.rota,
      versao: _versao,
      vazia: 'Esta missão ainda não tem etapas.',
      cabecalho: [
        if (widget.edita) ...[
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
                    if (widget.edita)
                      Padding(
                        padding: const EdgeInsets.only(
                          left: 12,
                          right: 12,
                          bottom: 6,
                        ),
                        child: Wrap(
                          spacing: 8,
                          children: [
                            TextButton(
                              onPressed: _ocupada ? null : () => _editar(item),
                              child: const Text('Editar'),
                            ),
                            TextButton(
                              onPressed: _ocupada ? null : () => _remover(item),
                              child: const Text('Remover'),
                            ),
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

String _novoIdEtapa() {
  final aleatorio = Random.secure();
  final bytes = List<int>.generate(16, (_) => aleatorio.nextInt(256));
  bytes[6] = (bytes[6] & 0x0F) | 0x40;
  bytes[8] = (bytes[8] & 0x3F) | 0x80;
  final hex = bytes
      .map((byte) => byte.toRadixString(16).padLeft(2, '0'))
      .join();
  return '${hex.substring(0, 8)}-${hex.substring(8, 12)}-${hex.substring(12, 16)}-'
      '${hex.substring(16, 20)}-${hex.substring(20)}';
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
  late final _id = widget.etapa?['etapaId'] as String? ?? _novoIdEtapa();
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
          'titulo': _titulo.text.trim(),
          'ordem': int.parse(_ordem.text),
          'prazo': _prazo == null ? null : diaIso(_prazo!),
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
