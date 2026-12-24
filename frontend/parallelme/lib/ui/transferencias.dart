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
    required this.vidaNome,
    required this.usuarioId,
    required this.proprietario,
    required this.participantes,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String vidaNome;
  final String usuarioId;
  final bool proprietario;
  final List<Dados> participantes;

  @override
  State<TransferenciasTela> createState() => _TransferenciasTelaState();
}

class _TransferenciasTelaState extends State<TransferenciasTela> {
  String get _rota => '${widget.rotaVida}/transferencias';
  int _versao = 0;

  Future<void> _solicitar(List<Dados> destinos) async {
    final resultado = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _NovaTransferenciaTela(
          api: widget.api,
          rota: _rota,
          participantes: destinos,
          vidaNome: widget.vidaNome,
        ),
      ),
    );
    if (resultado != true || !mounted) return;
    setState(() => _versao++);
    ScaffoldMessenger.of(context).showSnackBar(
      const SnackBar(
        content: Text('Solicitação registrada. Aguardando o destinatário.'),
      ),
    );
  }

  Future<void> _abrirDetalhe(
    Dados pedido,
    String titulo,
    bool destinatario,
  ) async {
    final aceitou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _DetalheTransferenciaTela(
          api: widget.api,
          rota: _rota,
          pedido: pedido,
          vidaNome: widget.vidaNome,
          titulo: titulo,
          destinatario: destinatario,
          podeCancelar:
              widget.proprietario &&
              pedido['proprietarioAtualUsuarioId'] == widget.usuarioId,
        ),
      ),
    );
    if (!mounted) return;
    if (aceitou == true) {
      Navigator.of(context).pop();
    } else {
      setState(() => _versao++);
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
            onPressed: () => setState(() => _versao++),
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
                      onPressed: () => _solicitar(destinos),
                      icon: const Icon(Icons.swap_horiz_rounded),
                      label: const Text('Solicitar transferência'),
                    ),
                ],
              ],
            ),
          ),
          const SizedBox(height: 14),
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
    final (texto, cor) =
        _statusTransferencia[item['status']] ??
        ('Situação indisponível', mutado);
    final outro =
        nomes[destinatario
            ? item['proprietarioAtualUsuarioId']
            : item['destinatarioUsuarioId']];
    final titulo = outro == null
        ? destinatario
              ? 'Solicitação recebida'
              : 'Solicitação enviada'
        : destinatario
        ? 'De $outro'
        : 'Para $outro';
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
                Text(titulo, style: Theme.of(context).textTheme.titleMedium),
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
            TextButton.icon(
              onPressed: () => _abrirDetalhe(item, titulo, destinatario),
              icon: const Icon(Icons.arrow_forward_rounded),
              label: const Text('Ver transferência'),
            ),
          ],
        ),
      ),
    );
  }
}

class _DetalheTransferenciaTela extends StatefulWidget {
  const _DetalheTransferenciaTela({
    required this.api,
    required this.rota,
    required this.pedido,
    required this.vidaNome,
    required this.titulo,
    required this.destinatario,
    required this.podeCancelar,
  });

  final ParallelMeApi api;
  final String rota;
  final Dados pedido;
  final String vidaNome;
  final String titulo;
  final bool destinatario;
  final bool podeCancelar;

  @override
  State<_DetalheTransferenciaTela> createState() =>
      _DetalheTransferenciaTelaState();
}

class _DetalheTransferenciaTelaState extends State<_DetalheTransferenciaTela> {
  bool _ocupado = false;
  String? _erro;

  Future<void> _aplicar({bool? aceitar}) async {
    if (_ocupado) return;
    final nome = aceitar == null
        ? 'Cancelar solicitação'
        : aceitar
        ? 'Aceitar propriedade'
        : 'Recusar transferência';
    final mensagem = switch (aceitar) {
      true => 'Você passará a administrar a realidade e seus participantes. A realidade ocupará uma vaga própria da sua conta.',
      false => 'A propriedade continuará com o titular atual.',
      null => 'O destinatário não poderá mais aceitar esta solicitação.',
    };
    if (!await revisarAcao(
          context,
          titulo: 'Revisar decisão sobre a transferência',
          item: widget.vidaNome,
          efeito: mensagem,
          confirmar: nome,
          icone: Icons.swap_horiz_rounded,
          dados: [
            ('Decisão', nome),
            ('Solicitação', widget.titulo),
            if (_destinoAnterior[widget.pedido['destinoProprietarioAtual']]
                case final String destino when aceitar == true)
              ('Papel do proprietário anterior', destino),
          ],
        ) ||
        !mounted ||
        _ocupado) {
      return;
    }
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final rota = '${widget.rota}/${widget.pedido['transferenciaId']}';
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
      ScaffoldMessenger.of(context)
          .showSnackBar(SnackBar(content: Text(mensagem)));
      Navigator.of(context).pop(aceitar == true);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final status = widget.pedido['status'];
    final (texto, cor) =
        _statusTransferencia[status] ?? ('Situação indisponível', mutado);
    final expiracao = widget.pedido['expiraEm'] as String;
    final destino = _destinoAnterior[widget.pedido['destinoProprietarioAtual']];
    final podeResponder = status == 1 && widget.destinatario;
    final podeCancelar = status == 1 && widget.podeCancelar;
    final tema = Theme.of(context);
    return PopScope(
      canPop: !_ocupado,
      child: Scaffold(
        appBar: AppBar(title: const Text('Detalhes da transferência')),
        body: ColunaCentral(
          largura: 680,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Icon(Icons.swap_horiz_rounded, color: ciano, size: 34),
                  const SizedBox(height: 12),
                  Text(widget.vidaNome, style: tema.textTheme.headlineSmall),
                  const SizedBox(height: 6),
                  Text(widget.titulo, style: tema.textTheme.titleMedium),
                  const SizedBox(height: 10),
                  StatusAcesso(texto, cor: cor),
                  const SizedBox(height: 14),
                  Text('Validade ${horarioFormatado(context, expiracao)}'),
                  if (destino != null) ...[
                    const Divider(height: 30),
                    Text(
                      'Papel do proprietário anterior após o aceite',
                      style: tema.textTheme.titleMedium,
                    ),
                    const SizedBox(height: 8),
                    Text(destino),
                  ],
                  if (podeResponder) ...[
                    const SizedBox(height: 16),
                    const Text(
                      'Ao aceitar, você assume a administração da realidade '
                      'e usa uma vaga de realidade própria na sua conta.',
                    ),
                  ],
                ],
              ),
            ),
            if (_erro case final String erro) ...[
              const SizedBox(height: 12),
              Aviso(erro, erro: true),
            ],
            if (_ocupado) const LinearProgressIndicator(),
            if (podeResponder || podeCancelar) ...[
              const SizedBox(height: 16),
              Wrap(
                spacing: 10,
                runSpacing: 10,
                children: [
                  if (podeResponder) ...[
                    FilledButton(
                      onPressed: _ocupado
                          ? null
                          : () => _aplicar(aceitar: true),
                      child: const Text('Aceitar propriedade'),
                    ),
                    OutlinedButton(
                      onPressed: _ocupado
                          ? null
                          : () => _aplicar(aceitar: false),
                      child: const Text('Recusar'),
                    ),
                  ],
                  if (podeCancelar)
                    OutlinedButton(
                      onPressed: _ocupado ? null : () => _aplicar(),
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
    required this.vidaNome,
  });

  final ParallelMeApi api;
  final String rota;
  final List<Dados> participantes;
  final String vidaNome;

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
    final destinoAtual = _destinoAtual;
    final participante = widget.participantes.firstWhere(
      (p) => p['usuarioId'] == _destinatario,
    );
    if (!await revisarAcao(
          context,
          titulo: 'Revisar solicitação de transferência',
          item: widget.vidaNome,
          efeito: 'A pessoa selecionada poderá assumir a propriedade ao aceitar a solicitação.',
          confirmar: 'Solicitar transferência',
          icone: Icons.swap_horiz_rounded,
          dados: [
            ('Novo proprietário', participante['nomeExibicao'] as String),
            if (_destinoAnterior[destinoAtual] case final String destino)
              ('Seu papel após o aceite', destino),
          ],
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
        'destinatarioId': participante['usuarioId'],
        'destinoProprietarioAtual': destinoAtual,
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
