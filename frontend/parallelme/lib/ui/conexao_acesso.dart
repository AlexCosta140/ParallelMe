part of 'acesso.dart';

class _ConexaoAcessoTela extends StatefulWidget {
  const _ConexaoAcessoTela({required this.api});

  final ParallelMeApi api;

  @override
  State<_ConexaoAcessoTela> createState() => _ConexaoAcessoTelaState();
}

class _ConexaoAcessoTelaState extends State<_ConexaoAcessoTela> {
  bool _verificando = false;
  bool _respondeu = false;
  String? _erro;

  Future<void> _verificar() async {
    if (_verificando || !widget.api.configurada) return;
    setState(() {
      _verificando = true;
      _respondeu = false;
      _erro = null;
    });
    try {
      final status = objeto(await widget.api.consultarStatus('visao-geral'));
      if (status['resumoIncidentes'] is! Dados) {
        throw const ApiFalha('O endereço respondeu com um formato inesperado.');
      }
      if (mounted) setState(() => _respondeu = true);
    } catch (erro) {
      if (!mounted) return;
      setState(
        () => _erro = switch (erro) {
          ApiFalha(:final status) when status != null =>
            'A consulta de status retornou HTTP $status. ${erroVisivel(erro)}',
          _ => erroVisivel(erro),
        },
      );
    } finally {
      if (mounted) setState(() => _verificando = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final configurada = widget.api.configurada;
    return EntradaFrame(
      titulo: 'Verificar conexão',
      voltar: true,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          PainelCosmos(
            child: Text(
              configurada
                  ? 'O endereço da API foi carregado. Consulte o status público para conferir a comunicação com o servidor.'
                  : 'Configure PARALLELME_API_BASE_URL na compilação do Flutter com o endereço da API.',
            ),
          ),
          const SizedBox(height: 12),
          if (_respondeu) ...[
            const Aviso('A API respondeu à consulta pública de status.'),
            TextButton(
              onPressed: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => StatusServicoTela(api: widget.api),
                ),
              ),
              child: const Text('Ver status do serviço'),
            ),
          ],
          if (_erro case final String erro) ...[
            Aviso(erro, erro: true),
            const SizedBox(height: 10),
          ],
          AcaoPrincipal(
            'Verificar agora',
            ocupado: _verificando,
            acao: configurada ? _verificar : null,
          ),
        ],
      ),
    );
  }
}
