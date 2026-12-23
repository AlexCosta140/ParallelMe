part of 'privacidade.dart';

String _situacaoConsentimento(Dados item) =>
    (item['statusConsentimento'] as String).replaceAll('_', ' ').toLowerCase();

bool _temParecer(Dados item) => ['respostaTitular', 'motivoIndeferimento'].any(
  (chave) => item[chave] is String && (item[chave] as String).trim().isNotEmpty,
);

class _RespostaTitularTela extends StatelessWidget {
  const _RespostaTitularTela({required this.item});

  final Dados item;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Resposta à solicitação')),
    body: ColunaCentral(
      largura: 740,
      children: [
        _cabecalhoSolicitacao(context, item),
        const SizedBox(height: 14),
        for (final (chave, titulo) in const [
          ('respostaTitular', 'Resposta da equipe'),
          ('motivoIndeferimento', 'Motivo do indeferimento'),
        ])
          if (item[chave] case final String texto
              when texto.trim().isNotEmpty) ...[
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(titulo, style: Theme.of(context).textTheme.titleMedium),
                  const SizedBox(height: 8),
                  SelectableText(texto),
                ],
              ),
            ),
            const SizedBox(height: 10),
          ],
      ],
    ),
  );
}

Widget _cabecalhoSolicitacao(BuildContext context, Dados item) => PainelCosmos(
  child: Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      Text(
        _tipos[item['tipoSolicitacao']] ?? 'Solicitação',
        style: Theme.of(context).textTheme.titleLarge,
      ),
      const SizedBox(height: 8),
      SelectableText('Protocolo ${item['protocolo']}'),
      Text(_estados[item['statusSolicitacao']] ?? 'Status indisponível'),
      if (item['dataConclusao'] case final String data)
        Text('Concluída em ${horarioFormatado(context, data)}'),
    ],
  ),
);

class _ComplementoTitularTela extends StatelessWidget {
  const _ComplementoTitularTela({
    required this.api,
    required this.item,
    required this.evento,
    required this.pergunta,
  });

  final ParallelMeApi api;
  final Dados item;
  final int evento;
  final String pergunta;

  @override
  Widget build(BuildContext context) => _AcaoTitularTela(
    api: api,
    titulo: 'Complementar solicitação',
    botao: 'Enviar complemento',
    caminho: "$_rota/${item['solicitacaoPrivacidadeId']}/complemento",
    sucesso: 'Complemento enviado.',
    conteudo: [
      _cabecalhoSolicitacao(context, item),
      const SizedBox(height: 12),
      PainelCosmos(child: SelectableText(pergunta)),
    ],
    dados: (texto) => {'eventoId': evento, 'resposta': texto},
    pedirResposta: true,
  );
}

class _CancelarPedidoTitularTela extends StatelessWidget {
  const _CancelarPedidoTitularTela({required this.api, required this.item});

  final ParallelMeApi api;
  final Dados item;

  @override
  Widget build(BuildContext context) => _AcaoTitularTela(
    api: api,
    titulo: 'Revisar cancelamento do pedido',
    botao: 'Confirmar cancelamento',
    caminho: "$_rota/${item['solicitacaoPrivacidadeId']}/cancelar",
    sucesso: 'Solicitação cancelada.',
    conteudo: [
      _cabecalhoSolicitacao(context, item),
      const SizedBox(height: 12),
      const Aviso('Ao confirmar, a equipe deixará de analisar este pedido.'),
    ],
    dados: (_) => {},
  );
}

class _DetalheConsentimentoTela extends StatelessWidget {
  const _DetalheConsentimentoTela({required this.api, required this.item});

  final ParallelMeApi api;
  final Dados item;

  @override
  Widget build(BuildContext context) {
    final detalhe = PainelCosmos(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            item['nome'] as String,
            style: Theme.of(context).textTheme.headlineSmall,
          ),
          const SizedBox(height: 10),
          Text('Situação: ${_situacaoConsentimento(item)}'),
          if (item['baseLegal'] case final String texto)
            Text('Base legal: ${texto.replaceAll('_', ' ').toLowerCase()}'),
          if (item['versaoAviso'] case final String versao)
            Text('Versão do aviso: $versao'),
          for (final (chave, titulo) in const [
            ('dataConcessao', 'Concedido em'),
            ('dataRevogacao', 'Revogado em'),
            ('dataExpiracao', 'Expira em'),
          ])
            if (item[chave] case final String data)
              Text('$titulo ${horarioFormatado(context, data)}'),
        ],
      ),
    );
    if (item['revogavel'] == true) {
      return _AcaoTitularTela(
        api: api,
        titulo: 'Detalhes do consentimento',
        botao: 'Revogar consentimento',
        caminho:
            "api/privacidade/consentimentos/${item['consentimentoId']}/revogar",
        sucesso: 'Consentimento revogado.',
        confirmacao: 'O consentimento para “${item['nome']}” será revogado.',
        conteudo: [detalhe],
        dados: (_) => {},
      );
    }
    return Scaffold(
      appBar: AppBar(title: const Text('Detalhes do consentimento')),
      body: ColunaCentral(largura: 680, children: [detalhe]),
    );
  }
}

class _AcaoTitularTela extends StatefulWidget {
  const _AcaoTitularTela({
    required this.api,
    required this.titulo,
    required this.botao,
    required this.caminho,
    required this.sucesso,
    required this.conteudo,
    required this.dados,
    this.pedirResposta = false,
    this.confirmacao,
  });

  final ParallelMeApi api;
  final String titulo;
  final String botao;
  final String caminho;
  final String sucesso;
  final List<Widget> conteudo;
  final Dados Function(String texto) dados;
  final bool pedirResposta;
  final String? confirmacao;

  @override
  State<_AcaoTitularTela> createState() => _AcaoTitularTelaState();
}

class _AcaoTitularTelaState extends State<_AcaoTitularTela> {
  final _form = GlobalKey<FormState>();
  final _resposta = TextEditingController();
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _resposta.dispose();
    super.dispose();
  }

  Future<void> _enviar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    if (widget.confirmacao case final String mensagem) {
      if (!await confirmarAcao(
            context,
            '${widget.botao}?',
            mensagem,
            'Confirmar',
          ) ||
          !mounted ||
          _ocupado) {
        return;
      }
    }
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar(
        'POST',
        widget.caminho,
        widget.dados(_resposta.text.trim()),
      );
      if (!mounted) return;
      ScaffoldMessenger.of(context)
          .showSnackBar(SnackBar(content: Text(widget.sucesso)));
      Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) {
        setState(() {
          _ocupado = false;
          _erro = erroVisivel(erro);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: Text(widget.titulo)),
      body: Form(
        key: _form,
        child: ColunaCentral(
          largura: 700,
          children: [
            ...widget.conteudo,
            const SizedBox(height: 14),
            if (widget.pedirResposta)
              TextFormField(
                controller: _resposta,
                enabled: !_ocupado,
                validator: obrigatorio,
                minLines: 3,
                maxLines: 8,
                maxLength: 1500,
                decoration: const InputDecoration(labelText: 'Sua resposta'),
              ),
            if (_erro case final String erro) ...[
              Aviso(erro, erro: true),
              const SizedBox(height: 8),
            ],
            AcaoPrincipal(widget.botao, ocupado: _ocupado, acao: _enviar),
          ],
        ),
      ),
    ),
  );
}
