part of 'conversa_sala.dart';

typedef _PontoMensagem = ({String mensagemId, int numeroSequencial});

class _BuscarMensagemTela extends StatefulWidget {
  const _BuscarMensagemTela({
    required this.api,
    required this.rota,
    required this.compartilhamento,
  });

  final ParallelMeApi api;
  final String rota;
  final String? compartilhamento;

  @override
  State<_BuscarMensagemTela> createState() => _BuscarMensagemTelaState();
}

class _BuscarMensagemTelaState extends State<_BuscarMensagemTela> {
  final _form = GlobalKey<FormState>();
  final _termo = TextEditingController();
  bool _buscando = false;
  String? _erro;
  String? _semResultado;

  @override
  void dispose() {
    _termo.dispose();
    super.dispose();
  }

  Future<void> _buscar() async {
    if (_buscando || !_form.currentState!.validate()) return;
    final termo = _termo.text.trim();
    FocusScope.of(context).unfocus();
    setState(() {
      _buscando = true;
      _erro = null;
      _semResultado = null;
    });
    try {
      final resultado = await widget.api.obter(
        rotaComCompartilhamento(widget.rota, widget.compartilhamento, {
          'termo': termo,
        }),
      );
      if (!mounted) return;
      final id = resultado['mensagemId'];
      final numero = resultado['numeroSequencial'];
      if (id is String && id.isNotEmpty && numero is int && numero > 0) {
        Navigator.of(context).pop((mensagemId: id, numeroSequencial: numero));
        return;
      }
      setState(
        () => _semResultado = 'Nenhuma mensagem encontrada para “$termo”.',
      );
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _buscando = false);
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Buscar nesta conversa')),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 680,
        children: [
          TextFormField(
            controller: _termo,
            enabled: !_buscando,
            maxLength: 120,
            textInputAction: TextInputAction.search,
            onFieldSubmitted: (_) => _buscar(),
            validator: (valor) => (valor?.trim().length ?? 0) < 2
                ? 'Informe pelo menos dois caracteres.'
                : null,
            decoration: const InputDecoration(
              labelText: 'Palavra ou trecho',
              prefixIcon: Icon(Icons.search_rounded),
            ),
          ),
          const SizedBox(height: 10),
          const Text(
            'A busca abre a mensagem mais recente que contém o termo.',
          ),
          if (_erro case final String erro) ...[
            const SizedBox(height: 12),
            Aviso(erro, erro: true),
          ],
          if (_semResultado case final String mensagem) ...[
            const SizedBox(height: 12),
            Aviso(mensagem),
          ],
          const SizedBox(height: 14),
          AcaoPrincipal('Buscar mensagem', ocupado: _buscando, acao: _buscar),
        ],
      ),
    ),
  );
}

class _LerMensagemTela extends StatelessWidget {
  const _LerMensagemTela({required this.mensagem, required this.proprietaria});

  final Dados mensagem;
  final bool proprietaria;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    final autor = mensagem['papel'] == 3
        ? 'Eu Paralelo'
        : proprietaria
        ? 'Você'
        : 'Autor da conversa';
    return Scaffold(
      appBar: AppBar(title: const Text('Ler mensagem')),
      body: ColunaCentral(
        largura: 720,
        children: [
          Text(autor, style: tema.textTheme.headlineSmall),
          const SizedBox(height: 8),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              if (mensagem['numeroSequencial'] case final int numero)
                Chip(label: Text('Mensagem $numero')),
              if (mensagem['dataCriacao'] case final String data)
                Chip(label: Text(horarioFormatado(context, data))),
              if (mensagem['respostaOriginalId'] != null)
                const Chip(label: Text('Nova versão')),
            ],
          ),
          const SizedBox(height: 14),
          SelectableText(
            mensagem['conteudo'] as String,
            style: tema.textTheme.bodyLarge?.copyWith(height: 1.65),
          ),
        ],
      ),
    );
  }
}
