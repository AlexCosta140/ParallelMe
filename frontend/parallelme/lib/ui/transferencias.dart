import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'participacao_ui.dart';

const _statusTransferencia = {
  1: ('Pendente', ambarMissao),
  2: ('Aceita', verdeMissao),
  3: ('Recusada', mutado),
  4: ('Expirada', mutado),
  5: ('Cancelada', mutado),
  6: ('Revogada', mutado),
};

const _destinos = {
  1: 'Permanecer como editor',
  2: 'Permanecer como leitor',
  3: 'Sair da realidade',
};

const _destinoAnterior = {
  1: 'O proprietário atual passará a ser editor.',
  2: 'O proprietário atual passará a ser leitor.',
  3: 'O proprietário atual sairá da realidade.',
};

class TransferenciasTela extends StatefulWidget {
  const TransferenciasTela({
    super.key,
    required this.api,
    required this.rotaVida,
    required this.usuarioId,
    required this.proprietario,
    required this.participantes,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String usuarioId;
  final bool proprietario;
  final List<Dados> participantes;

  @override
  State<TransferenciasTela> createState() => _TransferenciasTelaState();
}

class _TransferenciasTelaState extends State<TransferenciasTela> {
  String get _rota => '${widget.rotaVida}/transferencias';
  int _versao = 0;
  bool _ocupado = false;
  String? _erro;

  Future<void> _solicitar(List<Dados> destinos) async {
    final resultado = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _NovaTransferenciaTela(
          api: widget.api,
          rota: _rota,
          participantes: destinos,
        ),
      ),
    );
    if (resultado != true || !mounted) return;
    setState(() {
      _versao++;
      _erro = null;
    });
    ScaffoldMessenger.of(context).showSnackBar(
      const SnackBar(
        content: Text('Solicitação registrada. Aguardando o destinatário.'),
      ),
    );
  }

  Future<void> _aplicar(Dados pedido, {bool? aceitar}) async {
    if (_ocupado) return;
    final nome = aceitar == null
        ? 'Cancelar solicitação'
        : aceitar
        ? 'Aceitar propriedade'
        : 'Recusar transferência';
    final mensagem = switch (aceitar) {
      true =>
        'Você passará a administrar a realidade e seus participantes. A realidade ocupará uma vaga própria da sua conta.',
      false => 'A propriedade continuará com o titular atual.',
      null => 'O destinatário não poderá mais aceitar esta solicitação.',
    };
    if (!await confirmarAcao(context, '$nome?', mensagem, nome) ||
        !mounted ||
        _ocupado)
      return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final rota = '$_rota/${pedido['transferenciaId']}';
      if (aceitar == null) {
        await widget.api.excluir(rota);
      } else {
        await widget.api.gravar('POST', '$rota/responder', {
          'aceitar': aceitar,
        });
      }
      if (!mounted) return;
      final mensagem = switch (aceitar) {
        true => 'Você agora é o proprietário desta realidade.',
        false => 'Transferência recusada.',
        null => 'Solicitação cancelada.',
      };
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text(mensagem)));
      if (aceitar == true) {
        Navigator.of(context).pop();
      } else {
        setState(() => _versao++);
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final nomes = {
      for (final item in widget.participantes)
        item['usuarioId']: item['nomeExibicao'] as String,
    };
    final destinos = widget.participantes
        .where(
          (p) =>
              p['usuarioId'] != widget.usuarioId &&
              (p['papel'] == PapelVida.editor.codigo ||
                  p['papel'] == PapelVida.leitor.codigo),
        )
        .toList();
    return Scaffold(
      appBar: AppBar(
        title: const Text('Transferência de propriedade'),
        actions: [
          IconButton(
            tooltip: 'Atualizar solicitações',
            icon: const Icon(Icons.refresh_rounded),
            onPressed: _ocupado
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
        rota: _rota,
        versao: _versao,
        vazia: 'Nenhuma solicitação de transferência para esta conta.',
        cabecalho: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Icon(Icons.swap_horiz_rounded, color: ciano, size: 34),
                const SizedBox(height: 10),
                Text(
                  'Propriedade da realidade',
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                const SizedBox(height: 10),
                const Text(
                  'A transferência é concluída quando o destinatário aceita e tem uma vaga disponível na conta.',
                ),
                if (widget.proprietario) ...[
                  const SizedBox(height: 12),
                  if (destinos.isEmpty)
                    Text(
                      'Conclua a inclusão de outro participante para solicitar a transferência.',
                      style: TextStyle(
                        color: Theme.of(context).colorScheme.onSurfaceVariant,
                      ),
                    )
                  else
                    FilledButton.icon(
                      onPressed: _ocupado ? null : () => _solicitar(destinos),
                      icon: const Icon(Icons.swap_horiz_rounded),
                      label: const Text('Solicitar transferência'),
                    ),
                ],
              ],
            ),
          ),
          const SizedBox(height: 14),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
        ],
        montar: (itens) => Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [for (final item in itens) _cartao(item, nomes)],
        ),
      ),
    );
  }

  Widget _cartao(Dados item, Map<Object?, String> nomes) {
    final destinatario = item['destinatarioUsuarioId'] == widget.usuarioId;
    final pendente = item['status'] == 1;
    final (texto, cor) =
        _statusTransferencia[item['status']] ??
        ('Situação indisponível', mutado);
    final outro =
        nomes[destinatario
            ? item['proprietarioAtualUsuarioId']
            : item['destinatarioUsuarioId']];
    return Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: PainelCosmos(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Wrap(
              spacing: 10,
              runSpacing: 8,
              crossAxisAlignment: WrapCrossAlignment.center,
              children: [
                Text(
                  outro == null
                      ? destinatario
                            ? 'Solicitação recebida'
                            : 'Solicitação enviada'
                      : destinatario
                      ? 'De $outro'
                      : 'Para $outro',
                  style: Theme.of(context).textTheme.titleMedium,
                ),
                StatusAcesso(texto, cor: cor),
              ],
            ),
            if (_destinoAnterior[item['destinoProprietarioAtual']]
                case final String destino)
              Text(destino),
            const SizedBox(height: 8),
            Text(
              'Validade ${horarioFormatado(context, item['expiraEm'] as String)}',
              style: TextStyle(
                color: Theme.of(context).colorScheme.onSurfaceVariant,
              ),
            ),
            if (pendente) ...[
              const SizedBox(height: 10),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  if (destinatario) ...[
                    FilledButton.tonal(
                      onPressed: _ocupado
                          ? null
                          : () => _aplicar(item, aceitar: true),
                      child: const Text('Aceitar propriedade'),
                    ),
                    OutlinedButton(
                      onPressed: _ocupado
                          ? null
                          : () => _aplicar(item, aceitar: false),
                      child: const Text('Recusar'),
                    ),
                  ] else if (widget.proprietario)
                    TextButton(
                      onPressed: _ocupado ? null : () => _aplicar(item),
                      child: const Text('Cancelar solicitação'),
                    ),
                ],
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _NovaTransferenciaTela extends StatefulWidget {
  const _NovaTransferenciaTela({
    required this.api,
    required this.rota,
    required this.participantes,
  });

  final ParallelMeApi api;
  final String rota;
  final List<Dados> participantes;

  @override
  State<_NovaTransferenciaTela> createState() => _NovaTransferenciaTelaState();
}

class _NovaTransferenciaTelaState extends State<_NovaTransferenciaTela> {
  final _form = GlobalKey<FormState>();
  String? _destinatario;
  int? _destinoAtual;
  bool _ocupado = false;
  String? _erro;

  Future<void> _enviar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final participante = widget.participantes.firstWhere(
      (p) => p['usuarioId'] == _destinatario,
    );
    if (!await confirmarAcao(
          context,
          'Solicitar transferência?',
          '${participante['nomeExibicao']} poderá assumir a propriedade ao aceitar a solicitação. '
              '${_destinoAnterior[_destinoAtual]}',
          'Solicitar',
        ) ||
        !mounted ||
        _ocupado)
      return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('POST', widget.rota, {
        'destinatarioId': _destinatario,
        'destinoProprietarioAtual': _destinoAtual,
      });
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupado = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Solicitar transferência')),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 680,
        children: [
          const Aviso(
            'O novo proprietário passará a gerenciar participantes, convites e configurações da realidade.',
          ),
          const SizedBox(height: 14),
          DropdownButtonFormField<String>(
            initialValue: _destinatario,
            isExpanded: true,
            decoration: const InputDecoration(labelText: 'Novo proprietário'),
            items: [
              for (final p in widget.participantes)
                DropdownMenuItem(
                  value: p['usuarioId'] as String,
                  child: Text(
                    '${p['nomeExibicao']} · ${PapelVida.de(p['papel'])?.nome}',
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
            ],
            onChanged: _ocupado
                ? null
                : (valor) => setState(() => _destinatario = valor),
            validator: (valor) =>
                valor == null ? 'Selecione um participante.' : null,
          ),
          const SizedBox(height: 12),
          DropdownButtonFormField<int>(
            initialValue: _destinoAtual,
            isExpanded: true,
            decoration: const InputDecoration(
              labelText: 'Seu papel após a transferência',
            ),
            items: [
              for (final item in _destinos.entries)
                DropdownMenuItem(value: item.key, child: Text(item.value)),
            ],
            onChanged: _ocupado
                ? null
                : (valor) => setState(() => _destinoAtual = valor),
            validator: (valor) =>
                valor == null ? 'Escolha como deseja continuar.' : null,
          ),
          const SizedBox(height: 16),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 10),
          ],
          AcaoPrincipal('Enviar solicitação', ocupado: _ocupado, acao: _enviar),
        ],
      ),
    ),
  );
}
