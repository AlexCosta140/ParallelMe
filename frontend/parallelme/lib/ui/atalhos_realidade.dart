part of 'realidade.dart';

class _CriarNaRealidadeTela extends StatelessWidget {
  const _CriarNaRealidadeTela({
    required this.nome,
    required this.criar,
    required this.conversar,
  });

  final String nome;
  final ValueChanged<TipoRegistro> criar;
  final VoidCallback conversar;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Criar na realidade')),
    body: ColunaCentral(
      largura: 680,
      children: [
        Text(nome, style: Theme.of(context).textTheme.headlineSmall),
        const SizedBox(height: 16),
        for (final (tipo, titulo, descricao) in const [
          (
            TipoRegistro.historia,
            'Escrever história',
            'Narre um acontecimento.',
          ),
          (
            TipoRegistro.memoria,
            'Registrar memória',
            'Guarde um fato ou uma lembrança.',
          ),
        ]) ...[
          Card(
            child: ListTile(
              leading: Icon(tipo.icone, color: ciano),
              title: Text(titulo),
              subtitle: Text(descricao),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => criar(tipo),
            ),
          ),
          const SizedBox(height: 10),
        ],
        Card(
          child: ListTile(
            leading: const Icon(Icons.forum_outlined, color: violeta),
            title: const Text('Preparar conversa'),
            subtitle: const Text('Escolha ou escreva uma pergunta.'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: conversar,
          ),
        ),
      ],
    ),
  );
}

class _SobreRealidadeTela extends StatefulWidget {
  const _SobreRealidadeTela({
    required this.api,
    required this.rota,
    required this.usuarioId,
  });

  final ParallelMeApi api;
  final String rota;
  final String usuarioId;

  @override
  State<_SobreRealidadeTela> createState() => _SobreRealidadeTelaState();
}

class _SobreRealidadeTelaState extends State<_SobreRealidadeTela> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Sobre esta realidade')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.obter(widget.rota)),
      montar: (vida) {
        final papel = PapelVida.de(vida['meuPapel']);
        final nome = vida['nome'] as String;
        return ColunaCentral(
          largura: 720,
          children: [
            if (vida['imagemCapaUrl'] != null) ...[
              CapaRealidade(
                api: widget.api,
                rotaVida: widget.rota,
                altura: 200,
              ),
              const SizedBox(height: 12),
            ],
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Icon(
                    iconeVida(vida['icone']),
                    color: corVida(vida['cor']),
                    size: 38,
                  ),
                  const SizedBox(height: 10),
                  Text(nome, style: Theme.of(context).textTheme.headlineSmall),
                  if (vida['descricao'] case final String descricao
                      when descricao.trim().isNotEmpty) ...[
                    const SizedBox(height: 10),
                    SelectableText(descricao),
                  ],
                  const SizedBox(height: 10),
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      Chip(
                        label: Text(
                          vida['statusVida'] == 1 ? 'Ativa' : 'Inativa',
                        ),
                      ),
                      if (vida['derivadaDeAlternativa'] == true)
                        const Chip(label: Text('Criada a partir de alternativa')),
                      if (papel != null)
                        StatusAcesso(papel.nome, cor: papel.cor),
                      if (vida['categoria'] case final Dados categoria)
                        if (categoria['nome'] case final String titulo)
                          Chip(label: Text(titulo)),
                    ],
                  ),
                  if (papel != null) Text(papel.descricao),
                  const SizedBox(height: 10),
                  if (vida['dataCriacao'] case final String data)
                    Text('Criada em ${horarioFormatado(context, data)}'),
                  if (vida['dataAlteracao'] case final String data)
                    Text('Atualizada em ${horarioFormatado(context, data)}'),
                ],
              ),
            ),
            if (vida['derivadaDeAlternativa'] == true)
              Card(
                child: ListTile(
                  leading: const Icon(Icons.alt_route_rounded, color: ciano),
                  title: const Text('Origem da realidade'),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _OrigemRealidadeTela(
                        api: widget.api,
                        rota: widget.rota,
                        usuarioId: widget.usuarioId,
                      ),
                    ),
                  ),
                ),
              ),
          ],
        );
      },
    ),
  );
}

class _OrigemRealidadeTela extends StatefulWidget {
  const _OrigemRealidadeTela({
    required this.api,
    required this.rota,
    required this.usuarioId,
  });

  final ParallelMeApi api;
  final String rota;
  final String usuarioId;

  @override
  State<_OrigemRealidadeTela> createState() => _OrigemRealidadeTelaState();
}

class _OrigemRealidadeTelaState extends State<_OrigemRealidadeTela> {
  late Future<Dados> _vida = widget.api.obter(widget.rota);

  void _atualizar() => setState(() => _vida = widget.api.obter(widget.rota));

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Origem da realidade')),
    body: Leitura(
      futuro: _vida,
      recarregar: _atualizar,
      montar: (vida) => ColunaCentral(
        largura: 720,
        children: [
          if (vida['origem'] case final Dados origem)
            Card(
              child: ListTile(
                leading: const Icon(Icons.public_outlined, color: ciano),
                title: Text(origem['nome'] as String),
                subtitle: const Text('Realidade de origem'),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () async {
                  await Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => RealidadeTela(
                        api: widget.api,
                        vidaId: origem['vidaId'] as String,
                        usuarioId: widget.usuarioId,
                      ),
                    ),
                  );
                  if (mounted) _atualizar();
                },
              ),
            )
          else
            const Aviso('A realidade de origem está indisponível para esta conta.'),
        ],
      ),
    ),
  );
}
