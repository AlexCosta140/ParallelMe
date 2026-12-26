part of 'multiverso.dart';

class _ColaboracaoMultiversoTela extends StatefulWidget {
  const _ColaboracaoMultiversoTela({
    required this.api,
    required this.responderConvite,
  });

  final ParallelMeApi api;
  final Future<void> Function() responderConvite;

  @override
  State<_ColaboracaoMultiversoTela> createState() =>
      _ColaboracaoMultiversoTelaState();
}

class _ColaboracaoMultiversoTelaState extends State<_ColaboracaoMultiversoTela> {
  late Future<Dados> _dados = widget.api.obter('api/vidas');

  void _atualizar() => setState(() => _dados = widget.api.obter('api/vidas'));

  Future<void> _abrir(Widget tela) async {
    await Navigator.of(context).push<bool>(
      MaterialPageRoute(builder: (_) => tela),
    );
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Colaboração'),
      actions: [
        IconButton(
          onPressed: _atualizar,
          tooltip: 'Atualizar acessos',
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final ativas = lista(dados['vidas']).where((vida) => vida['statusVida'] == 1);
        return ColunaCentral(
          largura: 820,
          children: [
            OutlinedButton.icon(
              onPressed: () async {
                await widget.responderConvite();
                if (mounted) _atualizar();
              },
              icon: const Icon(Icons.mark_email_read_outlined),
              label: const Text('Responder com código de convite'),
            ),
            const SizedBox(height: 12),
            if (ativas.isEmpty)
              const Aviso('Você ainda não tem realidades ativas para consultar.'),
            for (final vida in ativas) _cartao(vida),
          ],
        );
      },
    ),
  );

  Widget _cartao(Dados vida) {
    final nome = vida['nome'] as String;
    final rota = "api/vidas/${Uri.encodeComponent(vida['vidaId'] as String)}";
    final proprietaria = vida['souProprietario'] == true;
    final papel = proprietaria ? PapelVida.proprietario : PapelVida.de(vida['meuPapel']);
    return Card(
      child: ListTile(
        leading: Icon(iconeVida(vida['icone']), color: corVida(vida['cor'])),
        title: Text(nome),
        subtitle: Text(papel == null ? 'Papel indisponível' : 'Seu papel · ${papel.nome}'),
        onTap: () => _abrir(
          ParticipantesTela(api: widget.api, rotaVida: rota, vidaNome: nome, ativa: true),
        ),
        trailing: proprietaria
            ? IconButton(
                tooltip: 'Gerenciar convites',
                icon: const Icon(Icons.mail_outline_rounded),
                onPressed: () => _abrir(
                  ConvitesRealidadeTela(api: widget.api, rotaVida: rota, vidaNome: nome),
                ),
              )
            : const Icon(Icons.chevron_right_rounded),
      ),
    );
  }
}
