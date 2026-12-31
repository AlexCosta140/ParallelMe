import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'finalizacao_fluxo.dart';
import 'decisoes_ui.dart';
import 'participacao_ui.dart';

const _statusConvite = {
  1: ('Pendente', ambarMissao),
  2: ('Aceito', verdeMissao),
  3: ('Recusado', mutado),
  4: ('Expirado', mutado),
  5: ('Revogado', mutado),
};

class ConvitesRealidadeTela extends StatefulWidget {
  const ConvitesRealidadeTela({
    super.key,
    required this.api,
    required this.rotaVida,
    required this.vidaNome,
  });

  final ParallelMeApi api;
  final String rotaVida;
  final String vidaNome;

  @override
  State<ConvitesRealidadeTela> createState() => _ConvitesRealidadeTelaState();
}

class _ConvitesRealidadeTelaState extends State<ConvitesRealidadeTela> {
  int _versao = 0;
  String get _rota => '${widget.rotaVida}/convites';

  Future<void> _enviar() async {
    final enviou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _NovoConviteTela(api: widget.api, rota: _rota),
      ),
    );
    if (enviou == true && mounted) {
      setState(() => _versao++);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Convite na fila de envio por e-mail.')),
      );
    }
  }

  Future<void> _abrirDetalhe(Dados convite) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _DetalheConviteTela(
          api: widget.api,
          rota: _rota,
          vidaNome: widget.vidaNome,
          convite: convite,
        ),
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Convites'),
      actions: [
        IconButton(
          tooltip: 'Atualizar convites',
          icon: const Icon(Icons.refresh_rounded),
          onPressed: () => setState(() => _versao++),
        ),
      ],
    ),
    body: ListaPaginada(
      api: widget.api,
      rota: _rota,
      versao: _versao,
      vazia: 'Nenhum convite enviado nesta realidade.',
      cabecalho: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(Icons.mail_outline_rounded, color: violeta, size: 32),
              const SizedBox(height: 10),
              Text(
                widget.vidaNome,
                style: Theme.of(context).textTheme.titleLarge,
              ),
              const SizedBox(height: 8),
              const Text(
                'O código é enviado ao e-mail convidado. O acesso começa após o aceite.',
              ),
              const SizedBox(height: 14),
              FilledButton.icon(
                onPressed: _enviar,
                icon: const Icon(Icons.person_add_alt_outlined),
                label: const Text('Novo convite'),
              ),
            ],
          ),
        ),
        const SizedBox(height: 14),
      ],
      montar: (itens) => Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [for (final item in itens) _cartao(item)],
      ),
    ),
  );

  Widget _cartao(Dados item) {
    final estado = item['status'];
    final (texto, cor) =
        _statusConvite[estado] ?? ('Situação indisponível', mutado);
    return Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: PainelCosmos(
        padding: const EdgeInsets.all(18),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Wrap(
              crossAxisAlignment: WrapCrossAlignment.center,
              spacing: 10,
              runSpacing: 6,
              children: [
                Text(
                  item['email'] as String,
                  style: Theme.of(context).textTheme.titleMedium,
                ),
                StatusAcesso(texto, cor: cor),
              ],
            ),
            Text(
              [
                if (PapelVida.de(item['papel']) case final PapelVida papel)
                  papel.nome,
                'Validade ${horarioFormatado(context, item['expiraEm'] as String)}',
              ].join(' · '),
              style: TextStyle(
                color: Theme.of(context).colorScheme.onSurfaceVariant,
              ),
            ),
            TextButton.icon(
              onPressed: () => _abrirDetalhe(item),
              icon: const Icon(Icons.arrow_forward_rounded),
              label: const Text('Ver convite'),
            ),
          ],
        ),
      ),
    );
  }
}

class _DetalheConviteTela extends StatefulWidget {
  const _DetalheConviteTela({
    required this.api,
    required this.rota,
    required this.vidaNome,
    required this.convite,
  });

  final ParallelMeApi api;
  final String rota;
  final String vidaNome;
  final Dados convite;

  @override
  State<_DetalheConviteTela> createState() => _DetalheConviteTelaState();
}

class _DetalheConviteTelaState extends State<_DetalheConviteTela> {
  bool _ocupado = false;
  String? _erro;

  Future<void> _reenviar() async {
    final enviou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _NovoConviteTela(
          api: widget.api,
          rota: widget.rota,
          anterior: widget.convite,
        ),
      ),
    );
    if (enviou != true || !mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(
      const SnackBar(content: Text('Convite na fila de envio por e-mail.')),
    );
    Navigator.of(context).pop();
  }

  Future<void> _revogar() async {
    if (_ocupado ||
        !await revisarAcao(
          context,
          titulo: 'Revisar revogação do convite',
          item: widget.convite['email'] as String,
          efeito: 'O código enviado para este endereço perderá a validade.',
          confirmar: 'Revogar convite',
          icone: Icons.link_off_rounded,
          dados: [
            (
              'Validade',
              horarioFormatado(context, widget.convite['expiraEm'] as String),
            ),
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
      await widget.api.excluir('${widget.rota}/${widget.convite['conviteId']}');
      if (!mounted) return;
      ScaffoldMessenger.of(context)
          .showSnackBar(const SnackBar(content: Text('Convite revogado.')));
      Navigator.of(context).pop();
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final estado = widget.convite['status'];
    final (texto, cor) =
        _statusConvite[estado] ?? ('Situação indisponível', mutado);
    final papel = PapelVida.de(widget.convite['papel']);
    final expiracao = widget.convite['expiraEm'] as String;
    return PopScope(
      canPop: !_ocupado,
      child: Scaffold(
        appBar: AppBar(title: const Text('Detalhes do convite')),
        body: ColunaCentral(
          largura: 680,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Icon(
                    Icons.mail_outline_rounded,
                    color: violeta,
                    size: 34,
                  ),
                  const SizedBox(height: 12),
                  Text(
                    widget.vidaNome,
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  const SizedBox(height: 10),
                  SelectableText(widget.convite['email'] as String),
                  const SizedBox(height: 10),
                  StatusAcesso(texto, cor: cor),
                  const SizedBox(height: 14),
                  if (papel != null) ...[
                    Text('Acesso convidado: ${papel.nome}'),
                    Text(papel.descricao),
                    const SizedBox(height: 8),
                  ],
                  Text('Validade ${horarioFormatado(context, expiracao)}'),
                  if (estado == 1) ...[
                    const SizedBox(height: 10),
                    const Text(
                      'O acesso começa após o aceite do destinatário.',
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
            if (estado == 1 || estado == 4) ...[
              const SizedBox(height: 16),
              Wrap(
                spacing: 10,
                runSpacing: 10,
                children: [
                  FilledButton.tonalIcon(
                    onPressed: _ocupado ? null : _reenviar,
                    icon: const Icon(Icons.send_outlined),
                    label: const Text('Enviar novo código'),
                  ),
                  if (estado == 1)
                    OutlinedButton(
                      onPressed: _ocupado ? null : _revogar,
                      child: const Text('Revogar convite'),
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

class _NovoConviteTela extends StatefulWidget {
  const _NovoConviteTela({
    required this.api,
    required this.rota,
    this.anterior,
  });

  final ParallelMeApi api;
  final String rota;
  final Dados? anterior;

  @override
  State<_NovoConviteTela> createState() => _NovoConviteTelaState();
}

class _NovoConviteTelaState extends State<_NovoConviteTela> {
  final _form = GlobalKey<FormState>();
  late final _email = TextEditingController(
    text: widget.anterior?['email'] as String?,
  );
  late PapelVida _papel =
      PapelVida.de(widget.anterior?['papel']) ?? PapelVida.leitor;
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _email.dispose();
    super.dispose();
  }

  Future<void> _enviar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final email = _email.text.trim();
    final papel = _papel;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar envio de convite',
      item: email,
      efeito: 'O convite por e-mail dará acesso com o papel selecionado quando for aceito.',
      confirmar: 'Enviar convite',
      icone: Icons.mail_outline_rounded,
      dados: [('Papel', papel.nome)],
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('POST', widget.rota, {
        'email': email,
        'papel': papel.codigo,
      });
      if (mounted) Navigator.pop(context, true);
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
    appBar: AppBar(
      title: Text(
        widget.anterior == null ? 'Novo convite' : 'Enviar novo código',
      ),
    ),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 680,
        children: [
          if (widget.anterior?['status'] == 1) ...[
            const Aviso(
              'Ao enviar um novo código, o código anterior será revogado.',
            ),
            const SizedBox(height: 14),
          ],
          TextFormField(
            controller: _email,
            readOnly: widget.anterior != null,
            enabled: !_ocupado,
            keyboardType: TextInputType.emailAddress,
            maxLength: 320,
            autocorrect: false,
            textCapitalization: TextCapitalization.none,
            decoration: const InputDecoration(
              labelText: 'E-mail da pessoa convidada',
            ),
            validator: (valor) =>
                RegExp(r'^[^\s@]+@[^\s@]+$').hasMatch(valor?.trim() ?? '')
                ? null
                : 'Informe um e-mail válido.',
          ),
          const SizedBox(height: 12),
          SelecionarPapelVida(
            papel: _papel,
            alterar: _ocupado
                ? null
                : (papel) => setState(() => _papel = papel),
          ),
          const SizedBox(height: 18),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 10),
          ],
          AcaoPrincipal('Enviar convite', ocupado: _ocupado, acao: _enviar),
        ],
      ),
    ),
  );
}

class ResponderConviteTela extends StatefulWidget {
  const ResponderConviteTela({
    super.key,
    required this.api,
    required this.email,
  });

  final ParallelMeApi api;
  final String email;

  @override
  State<ResponderConviteTela> createState() => _ResponderConviteTelaState();
}

class _ResponderConviteTelaState extends State<ResponderConviteTela> {
  final _form = GlobalKey<FormState>();
  final _token = TextEditingController();
  bool _ocupado = false;
  bool _visivel = false;
  String? _erro;

  @override
  void dispose() {
    _token.dispose();
    super.dispose();
  }

  Future<void> _responder(bool aceitar) async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final token = _token.text.trim();
    if (aceitar) {
      final confirmou = await revisarAcao(
        context,
        titulo: 'Revisar aceite do convite',
        item: widget.email,
        efeito: 'A realidade será adicionada à sua conta se o convite estiver válido para este endereço.',
        confirmar: 'Aceitar convite',
        icone: Icons.mark_email_read_outlined,
      );
      if (!confirmou || !mounted || _ocupado) return;
    }
    if (!aceitar &&
        !await revisarAcao(
          context,
          titulo: 'Revisar recusa do convite',
          item: 'Convite informado',
          efeito:
              'Este código deixará de poder ser usado para aceitar o convite.',
          confirmar: 'Recusar convite',
          icone: Icons.mail_outline,
        ))
      return;
    if (!mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('POST', 'api/vidas/convites/responder', {
        'token': token,
        'aceitar': aceitar,
      });
      if (!mounted) return;
      _token.clear();
      if (aceitar) {
        await mostrarFinalizacaoFluxo(
          context,
          titulo: 'Convite aceito',
          resumo: 'Volte ao Multiverso para consultar a realidade compartilhada.',
          voltar: 'Voltar ao Multiverso',
        );
      }
      if (mounted) Navigator.pop(context, aceitar);
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupado = false;
          _erro = erro is ApiFalha && erro.status == 404
              ? 'O convite está indisponível. Confira o código, a validade e a conta convidada.'
              : erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Responder convite')),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Icon(Icons.mail_outline_rounded, color: ciano, size: 34),
                const SizedBox(height: 10),
                Text(
                  'Entrar em uma realidade',
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                const SizedBox(height: 8),
                Text('Cole o código enviado ao endereço ${widget.email}.'),
              ],
            ),
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _token,
            enabled: !_ocupado,
            obscureText: !_visivel,
            enableSuggestions: false,
            autocorrect: false,
            decoration: InputDecoration(
              labelText: 'Código de convite',
              hintText: '64 caracteres',
              suffixIcon: IconButton(
                tooltip: _visivel ? 'Ocultar código' : 'Mostrar código',
                onPressed: _ocupado
                    ? null
                    : () => setState(() => _visivel = !_visivel),
                icon: Icon(
                  _visivel
                      ? Icons.visibility_off_outlined
                      : Icons.visibility_outlined,
                ),
              ),
            ),
            validator: (valor) =>
                RegExp(r'^[A-Fa-f0-9]{64}$').hasMatch(valor?.trim() ?? '')
                ? null
                : 'Cole o código completo de 64 caracteres.',
          ),
          const SizedBox(height: 16),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
          AcaoPrincipal(
            'Aceitar convite',
            ocupado: _ocupado,
            acao: () => _responder(true),
          ),
          const SizedBox(height: 8),
          OutlinedButton(
            onPressed: _ocupado ? null : () => _responder(false),
            child: const Text('Recusar convite'),
          ),
        ],
      ),
    ),
  );
}
