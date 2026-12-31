part of 'bifurcacoes.dart';

class _RealidadeDaAlternativaTela extends StatefulWidget {
  const _RealidadeDaAlternativaTela({required this.api, required this.alternativa});

  final ParallelMeApi api;
  final Dados alternativa;

  @override
  State<_RealidadeDaAlternativaTela> createState() =>
      _RealidadeDaAlternativaTelaState();
}

class _RealidadeDaAlternativaTelaState extends State<_RealidadeDaAlternativaTela> {
  late Future<List<Dados>> _dados = _carregar();

  Future<List<Dados>> _carregar() => Future.wait([
    widget.api.obterConta(),
    widget.api.obter('api/vidas'),
  ]);

  void _atualizar() => setState(() => _dados = _carregar());

  String _limitar(String texto, int limite) =>
      texto.characters.take(limite).toString();

  Future<void> _continuar(String usuarioId) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => EditorVidaTela(
          api: widget.api,
          alternativaOrigemId: widget.alternativa['alternativaId'] as String,
          nomeSugerido: _limitar(widget.alternativa['titulo'] as String, 120),
          descricaoSugerida:
              _limitar(widget.alternativa['consequencia'] as String, 1000),
        ),
      ),
    );
    if (id == null || !mounted) return;
    Navigator.of(context).pushReplacement<void, void>(
      MaterialPageRoute(
        builder: (_) => RealidadeTela(
          api: widget.api,
          vidaId: id,
          usuarioId: usuarioId,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Nova realidade da alternativa')),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final perfil = objeto(dados.first['perfil']);
        final capacidade = objeto(dados.last['capacidade']);
        final podeCriar = capacidade['podeCriarVida'] == true;
        return ColunaCentral(
          largura: 720,
          children: [
            _AlternativaCartao(dados: widget.alternativa),
            const SizedBox(height: 14),
            const Text(
              'A nova realidade começa privada, com histórias, memórias e '
              'linha do tempo próprias. Você pode ajustar o título e a descrição '
              'sugeridos antes de criar.',
            ),
            const SizedBox(height: 12),
            if (!podeCriar)
              Aviso(
                capacidade['disponivel'] == true
                    ? 'Sua conta está sem vagas para criar outra realidade.'
                    : 'Não foi possível consultar as vagas da conta. Atualize para tentar novamente.',
              ),
            FilledButton.icon(
              onPressed: podeCriar
                  ? () => _continuar(perfil['usuarioId'] as String)
                  : null,
              icon: const Icon(Icons.edit_outlined),
              label: const Text('Continuar para o editor'),
            ),
          ],
        );
      },
    ),
  );
}
