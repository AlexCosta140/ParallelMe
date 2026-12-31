import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'fuso_conta.dart';
import 'preferencias_visuais.dart';
import 'decisoes_ui.dart';

const _situacoes = {
  'PENDENTE': 'Pendente',
  'ENTREGUE': 'Entregue',
  'IGNORADO': 'Ignorado',
  'CANCELADO': 'Cancelado',
};

String situacaoLembrete(Object? situacao) =>
    _situacoes[situacao] ?? 'Situação indisponível';

class LembretesMissaoTela extends StatefulWidget {
  const LembretesMissaoTela({
    super.key,
    required this.api,
    required this.rota,
    required this.agenda,
  });

  final ParallelMeApi api;
  final String rota;
  final bool agenda;

  @override
  State<LembretesMissaoTela> createState() => _LembretesMissaoTelaState();
}

class _LembretesMissaoTelaState extends State<LembretesMissaoTela> {
  int _versao = 0;
  bool _ocupada = false;
  String? _erro;

  Future<void> _agendar([Dados? atual]) async {
    final gravou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => EditorLembreteTela(
          api: widget.api,
          rota: widget.rota,
          atual: atual,
        ),
      ),
    );
    if (gravou == true && mounted)
      setState(() {
        _versao++;
        _erro = null;
      });
  }

  Future<void> _cancelar(Dados item) async {
    if (_ocupada) return;
    if (!await revisarAcao(
          context,
          titulo: 'Cancelar lembrete',
          item: horarioFormatado(context, item['agendadoEm'] as String),
          efeito: 'O lembrete deixará de ser enviado. '
              'A missão e suas etapas continuam disponíveis.',
          confirmar: 'Cancelar lembrete',
          icone: Icons.notifications_off_outlined,
          dados: [
            if (item['tituloMissao'] case final String titulo)
              ('Missão', titulo),
            ('Situação', situacaoLembrete(item['situacao'])),
          ],
        ) ||
        !mounted ||
        _ocupada)
      return;
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      await widget.api.excluir(
        '${widget.rota}/${item['lembreteId']}',
        versao: item['versao'] as String,
      );
      if (mounted) setState(() => _versao++);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupada = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Lembretes da missão'),
      actions: [
        IconButton(
          tooltip: 'Atualizar lembretes',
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
      rota: widget.rota,
      versao: _versao,
      vazia: 'Esta missão ainda não tem lembretes.',
      cabecalho: [
        if (widget.agenda) ...[
          Align(
            alignment: Alignment.centerLeft,
            child: FilledButton.icon(
              onPressed: _ocupada ? null : () => _agendar(),
              icon: const Icon(Icons.add_alert_outlined),
              label: const Text('Agendar lembrete'),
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
                    ListTile(
                      leading: const Icon(
                        Icons.notifications_outlined,
                        color: violeta,
                      ),
                      title: Text(
                        horarioFormatado(context, item['agendadoEm'] as String),
                      ),
                      subtitle: Text(situacaoLembrete(item['situacao'])),
                    ),
                    if (item['situacao'] == 'PENDENTE')
                      Padding(
                        padding: const EdgeInsets.only(
                          left: 12,
                          right: 12,
                          bottom: 6,
                        ),
                        child: Wrap(
                          spacing: 8,
                          children: [
                            if (widget.agenda)
                              TextButton(
                                onPressed: _ocupada
                                    ? null
                                    : () => _agendar(item),
                                child: const Text('Reagendar'),
                              ),
                            TextButton(
                              onPressed: _ocupada
                                  ? null
                                  : () => _cancelar(item),
                              child: const Text('Cancelar lembrete'),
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

class EditorLembreteTela extends StatefulWidget {
  const EditorLembreteTela({
    super.key,
    required this.api,
    required this.rota,
    this.atual,
  });
  final ParallelMeApi api;
  final String rota;
  final Dados? atual;

  @override
  State<EditorLembreteTela> createState() => _EditorLembreteState();
}

class _EditorLembreteState extends State<EditorLembreteTela> {
  late DateTime _instante =
      DateTime.tryParse(
        widget.atual?['agendadoEm'] as String? ?? '',
      )?.toUtc() ??
      DateTime.now().toUtc().add(const Duration(hours: 1));
  bool _ocupada = false;
  String? _erro;

  Future<void> _escolherDia() async {
    final inicio = DateUtils.dateOnly(noFusoPreferido(context, DateTime.now()));
    final fim = DateTime(inicio.year, inicio.month, inicio.day + 366);
    final horario = noFusoPreferido(context, _instante);
    final diaAtual = DateUtils.dateOnly(horario);
    final diaInicial = diaAtual.isBefore(inicio)
        ? inicio
        : diaAtual.isAfter(fim)
        ? fim
        : diaAtual;
    final data = await showDatePicker(
      context: context,
      initialDate: diaInicial,
      firstDate: inicio,
      lastDate: fim,
      helpText: 'Dia do lembrete',
    );
    if (mounted && data != null)
      _alterar(data, TimeOfDay.fromDateTime(horario));
  }

  Future<void> _escolherHorario() async {
    final horario = noFusoPreferido(context, _instante);
    final hora = await showTimePicker(
      context: context,
      initialTime: TimeOfDay.fromDateTime(horario),
      helpText: 'Horário do lembrete',
    );
    if (mounted && hora != null) _alterar(horario, hora);
  }

  void _alterar(DateTime dia, TimeOfDay hora) {
    final escolhido = criarNoFusoPreferido(context, dia, hora);
    if (escolhido.year != dia.year ||
        escolhido.month != dia.month ||
        escolhido.day != dia.day ||
        escolhido.hour != hora.hour ||
        escolhido.minute != hora.minute) {
      setState(
        () => _erro =
            'Esse horário não existe neste fuso na data indicada. Escolha outro horário.',
      );
      return;
    }
    setState(() {
      _instante = escolhido.toUtc();
      _erro = null;
    });
  }

  Future<void> _salvar() async {
    if (_ocupada) return;
    if (!_instante.isAfter(DateTime.now())) {
      setState(() => _erro = 'Escolha um dia e um horário futuros.');
      return;
    }
    final instante = _instante;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar horário do lembrete',
      item: horarioFormatado(context, instante.toIso8601String()),
      efeito: 'O lembrete será programado para a missão.',
      confirmar: widget.atual == null
          ? 'Agendar lembrete'
          : 'Reagendar lembrete',
      icone: Icons.schedule_rounded,
      dados: [
        ('Fuso horário', nomeFusoPreferido(context)),
        if (widget.atual?['agendadoEm'] case final String anterior)
          ('Horário anterior', horarioFormatado(context, anterior)),
      ],
    );
    if (!confirmou || !mounted || _ocupada) return;
    if (!instante.isAfter(DateTime.now())) {
      setState(
        () => _erro = 'O horário escolhido já passou. Escolha outro horário.',
      );
      return;
    }
    setState(() {
      _ocupada = true;
      _erro = null;
    });
    try {
      final atual = widget.atual;
      await widget.api.gravar(
        atual == null ? 'POST' : 'PUT',
        atual == null ? widget.rota : '${widget.rota}/${atual['lembreteId']}',
        {
          'agendadoEm': instante.toIso8601String(),
          if (atual != null) 'versao': atual['versao'],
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
  Widget build(BuildContext context) {
    final horario = noFusoPreferido(context, _instante);
    return Scaffold(
      appBar: AppBar(
        title: Text(
          widget.atual == null ? 'Agendar lembrete' : 'Reagendar lembrete',
        ),
      ),
      body: ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              children: [
                ListTile(
                  leading: const Icon(Icons.event_outlined, color: ciano),
                  title: const Text('Dia'),
                  subtitle: Text(dataPreferida(context, horario)),
                  onTap: _ocupada ? null : _escolherDia,
                ),
                ListTile(
                  leading: const Icon(Icons.schedule_rounded, color: violeta),
                  title: Text(nomeFusoPreferido(context)),
                  subtitle: Text(
                    horaPreferida(context, TimeOfDay.fromDateTime(horario)),
                  ),
                  onTap: _ocupada ? null : _escolherHorario,
                ),
              ],
            ),
          ),
          const SizedBox(height: 16),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
          AcaoPrincipal('Salvar lembrete', ocupado: _ocupada, acao: _salvar),
        ],
      ),
    );
  }
}
