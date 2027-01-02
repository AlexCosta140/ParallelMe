import 'dart:async';
import 'dart:math';

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_tts/flutter_tts.dart';

import '../agenda/agenda_modelo.dart';
import '../agenda/agenda_pessoal.dart';
import 'cosmos.dart';
import 'fuso_conta.dart';
import 'preferencias_visuais.dart';

part 'editor_minha_agenda.dart';
part 'assistente_minha_agenda.dart';

enum _FiltroAgenda {
  todos('Tudo'),
  proximos('Próximos'),
  pendentes('Pendentes'),
  vistos('Vistos'),
  notas('Anotações');

  const _FiltroAgenda(this.rotulo);
  final String rotulo;
}

class MinhaAgendaTela extends StatefulWidget {
  const MinhaAgendaTela({super.key, required this.agenda});

  final AgendaPessoal agenda;

  @override
  State<MinhaAgendaTela> createState() => _MinhaAgendaTelaState();
}

class _MinhaAgendaTelaState extends State<MinhaAgendaTela> {
  _FiltroAgenda _filtro = _FiltroAgenda.todos;
  bool _ocupada = false;
  AgendaPessoal get _agenda => widget.agenda;

  Future<void> _agir(Future<void> Function() acao) async {
    if (_ocupada) return;
    setState(() => _ocupada = true);
    try {
      await acao();
    } catch (erro) {
      if (mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(erroVisivel(erro))));
      }
    } finally {
      if (mounted) setState(() => _ocupada = false);
    }
  }

  Future<void> _editor({ItemAgenda? item, _RascunhoAgenda? rascunho}) async {
    final fuso = _fusoPadraoAgenda(context);
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _EditorAgenda(
          agenda: _agenda,
          item: item,
          rascunho: rascunho,
          fusoPadrao: fuso,
        ),
      ),
    );
  }

  Future<void> _excluir(ItemAgenda item) async {
    final confirma = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Excluir da agenda?'),
        content: Text('“${item.titulo}” e seus avisos serão excluídos.'),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Cancelar'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Excluir'),
          ),
        ],
      ),
    );
    if (mounted && confirma == true) await _agir(() => _agenda.excluir(item));
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: _agenda,
    builder: (context, _) {
      final tema = Theme.of(context);
      final cores = tema.colorScheme;
      final notas = _agenda.itens.where((item) => item.inicio == null);
      final mostrarTodos = _filtro == _FiltroAgenda.todos;
      final grupos = [
        if (mostrarTodos || _filtro == _FiltroAgenda.pendentes)
          ('Pendentes', _agenda.pendentes, Icons.alarm_on_outlined, true),
        if (mostrarTodos || _filtro == _FiltroAgenda.proximos)
          ('Próximos', _agenda.futuras, Icons.event_outlined, false),
        if (mostrarTodos || _filtro == _FiltroAgenda.vistos)
          ('Vistos', _agenda.vistas, Icons.task_alt_outlined, false),
      ];
      final proximo = _agenda.proximoAviso;
      return Scaffold(
        appBar: AppBar(
          title: const Text('Minha Agenda'),
          actions: [
            IconButton(
              tooltip: 'Sincronizar agenda',
              onPressed: _agenda.carregando ? null : _agenda.sincronizar,
              icon: const Icon(Icons.sync_rounded),
            ),
          ],
        ),
        body: ColunaCentral(
          largura: 840,
          children: [
            Card(
              color: cores.primaryContainer.withValues(alpha: .30),
              child: Padding(
                padding: const EdgeInsets.symmetric(vertical: 8),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    SwitchListTile(
                      value: _agenda.avisos,
                      onChanged: _ocupada || !_agenda.carregada
                          ? null
                          : (valor) => _agir(() => _agenda.mudarAvisos(valor)),
                      title: const Text('Avisos neste aparelho'),
                      subtitle: Text(
                        !_agenda.avisos
                            ? 'Ative para receber lembretes.'
                            : proximo == null
                            ? 'Nenhum aviso agendado.'
                            : 'Próximo aviso · ${_formatarInstanteAgenda(context, proximo)}',
                      ),
                      secondary: Icon(
                        Icons.notifications_active_outlined,
                        color: cores.primary,
                      ),
                    ),
                    if (_agenda.avisos && kIsWeb)
                      const Padding(
                        padding: EdgeInsets.fromLTRB(16, 0, 16, 8),
                        child: Text(
                          'No navegador, mantenha o ParallelMe aberto para receber os avisos.',
                        ),
                      ),
                    if (_agenda.avisos &&
                        !kIsWeb &&
                        defaultTargetPlatform == TargetPlatform.android &&
                        !_agenda.notificacoes.horarioExato)
                      Padding(
                        padding: const EdgeInsets.symmetric(horizontal: 12),
                        child: Align(
                          alignment: Alignment.centerLeft,
                          child: TextButton(
                            onPressed: _ocupada
                                ? null
                                : () => _agir(_agenda.pedirHorarioExato),
                            child: const Text(
                              'Permitir horários mais precisos',
                            ),
                          ),
                        ),
                      ),
                  ],
                ),
              ),
            ),
            if (_agenda.erroAvisos case final String mensagem)
              Aviso(mensagem, erro: true),
            if (_agenda.possuiConfirmacaoLocal)
              const Aviso(
                'Algumas confirmações serão sincronizadas quando a conexão voltar.',
              ),
            if (_agenda.erro case final Object erro)
              Aviso(erroVisivel(erro), erro: true),
            if (_agenda.carregando && !_agenda.carregada)
              const LinearProgressIndicator(),
            const SizedBox(height: 16),
            Wrap(
              spacing: 10,
              runSpacing: 8,
              children: [
                FilledButton.icon(
                  onPressed: _agenda.carregada ? () => _editor() : null,
                  icon: const Icon(Icons.add_rounded),
                  label: const Text('Novo item'),
                ),
                OutlinedButton.icon(
                  onPressed: !_agenda.carregada
                      ? null
                      : () => Navigator.of(context).push<void>(
                          MaterialPageRoute(
                            builder: (_) => _AssistenteAgenda(
                              agenda: _agenda,
                              editar: (item, rascunho) =>
                                  _editor(item: item, rascunho: rascunho),
                            ),
                          ),
                        ),
                  icon: const Icon(Icons.forum_outlined),
                  label: const Text('Assistente da agenda'),
                ),
              ],
            ),
            const SizedBox(height: 16),
            Wrap(
              spacing: 8,
              runSpacing: 4,
              children: [
                for (final filtro in _FiltroAgenda.values)
                  ChoiceChip(
                    label: Text(filtro.rotulo),
                    selected: _filtro == filtro,
                    onSelected: (_) => setState(() => _filtro = filtro),
                  ),
              ],
            ),
            const SizedBox(height: 16),
            for (final (titulo, ocorrencias, icone, pendente) in grupos)
              if (ocorrencias.isNotEmpty || !mostrarTodos) ...[
                Text(titulo, style: tema.textTheme.titleLarge),
                const SizedBox(height: 6),
                if (ocorrencias.isEmpty && _agenda.carregada)
                  const Aviso('Nenhum compromisso nesta lista.'),
                for (final ocorrencia in ocorrencias)
                  _cartao(
                    ocorrencia.item,
                    icone,
                    complemento: _formatarInstanteAgenda(
                      context,
                      ocorrencia.quando,
                    ),
                    ocorrencia: pendente ? ocorrencia : null,
                  ),
                const SizedBox(height: 16),
              ],
            if (_filtro == _FiltroAgenda.notas ||
                (mostrarTodos && notas.isNotEmpty)) ...[
              Text('Anotações', style: tema.textTheme.titleLarge),
              const SizedBox(height: 6),
              if (notas.isEmpty && _agenda.carregada)
                const Aviso('Nenhuma anotação.'),
              for (final item in notas) _cartao(item, Icons.notes_rounded),
            ],
            if (mostrarTodos && _agenda.carregada && _agenda.itens.isEmpty)
              const Aviso(
                'Sua agenda está vazia. Adicione um compromisso ou uma anotação.',
              ),
          ],
        ),
      );
    },
  );

  Widget _cartao(
    ItemAgenda item,
    IconData icone, {
    String? complemento,
    OcorrenciaAgenda? ocorrencia,
  }) {
    final detalhes = [
      ?complemento,
      if (item.repeticao != RepeticaoAgenda.unica) item.repeticao.rotulo,
      if (item.anotacao.isNotEmpty) item.anotacao,
    ].join('\n');
    return Card(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          ListTile(
            leading: Icon(icone, color: Theme.of(context).colorScheme.primary),
            title: Text(item.titulo),
            subtitle: detalhes.isEmpty
                ? null
                : Text(detalhes, maxLines: 4, overflow: TextOverflow.ellipsis),
            onTap: _ocupada ? null : () => _editor(item: item),
            trailing: PopupMenuButton<String>(
              tooltip: 'Opções do item',
              enabled: !_ocupada,
              onSelected: (acao) =>
                  acao == 'editar' ? _editor(item: item) : _excluir(item),
              itemBuilder: (_) => const [
                PopupMenuItem(value: 'editar', child: Text('Editar')),
                PopupMenuItem(value: 'excluir', child: Text('Excluir')),
              ],
            ),
          ),
          if (ocorrencia != null)
            Padding(
              padding: const EdgeInsets.fromLTRB(12, 0, 12, 8),
              child: Align(
                alignment: Alignment.centerRight,
                child: TextButton.icon(
                  onPressed: _ocupada
                      ? null
                      : () => _agir(() => _agenda.marcarVista(ocorrencia)),
                  icon: const Icon(Icons.done_rounded),
                  label: const Text('Marcar como visto'),
                ),
              ),
            ),
        ],
      ),
    );
  }
}

String _formatarInstanteAgenda(BuildContext context, DateTime data) {
  final noFuso = noFusoPreferido(context, data);
  final dia = MaterialLocalizations.of(context).formatShortDate(noFuso);
  return '$dia às ${horaPreferida(context, TimeOfDay.fromDateTime(noFuso))}';
}

String _fusoPadraoAgenda(BuildContext context) {
  final preferencias = PreferenciasVisuais.de(context);
  final fuso = preferencias?['fusoHorarioId'] as String?;
  if (preferencias?['fusoHorarioAutomatico'] == false && fuso != null) {
    return fuso;
  }
  return 'America/Sao_Paulo';
}
