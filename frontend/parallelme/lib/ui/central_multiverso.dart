part of 'multiverso.dart';

class _CentralMultiversoTela extends StatelessWidget {
  const _CentralMultiversoTela({
    required this.api,
    required this.abrirAgenda,
    required this.usuarioId,
    required this.vidas,
    required this.abrirRealidade,
    required this.responderConvite,
  });

  final ParallelMeApi api;
  final Future<void> Function() abrirAgenda;
  final String usuarioId;
  final List<Dados> vidas;
  final Future<void> Function(Dados) abrirRealidade;
  final Future<void> Function() responderConvite;

  void _abrir(BuildContext context, Widget tela) {
    Navigator.of(context).push<void>(MaterialPageRoute(builder: (_) => tela));
  }

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: const Text('Central de Controle')),
      body: ColunaCentral(
        largura: 820,
        children: [
          Text('Atividade', style: tema.titleLarge),
          const SizedBox(height: 8),
          Card(
            child: ListTile(
              leading: const Icon(Icons.calendar_month_outlined, color: ciano),
              title: const Text('Minha Agenda'),
              subtitle: const Text(
                'Consulte compromissos, anotações e lembretes pessoais.',
              ),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: abrirAgenda,
            ),
          ),
          Card(
            child: ListTile(
              leading: const Icon(Icons.flag_outlined, color: ciano),
              title: const Text('Próximos marcos'),
              subtitle: const Text(
                'Consulte os marcos agendados nas realidades ativas.',
              ),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => _abrir(
                context,
                _AtividadeRecenteTela(
                  api: api,
                  usuarioId: usuarioId,
                  vidas: vidas,
                  proximosMarcos: true,
                ),
              ),
            ),
          ),
          for (final (diaria, titulo, descricao, icone) in const [
            (
              true,
              'Pulso do Dia',
              'Veja o que mudou nas suas realidades hoje.',
              Icons.bolt_outlined,
            ),
            (
              false,
              'Resumo do Multiverso',
              'Consulte a semana, compare períodos e veja missões concluídas.',
              Icons.insights_outlined,
            ),
          ])
            Card(
              child: ListTile(
                leading: Icon(icone, color: ciano),
                title: Text(titulo),
                subtitle: Text(descricao),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(
                  context,
                  _AtividadeMultiversoTela(
                    api: api,
                    usuarioId: usuarioId,
                    vidas: vidas,
                    abrir: abrirRealidade,
                    diaria: diaria,
                  ),
                ),
              ),
            ),
          Card(
            child: ListTile(
              leading: const Icon(Icons.event_note_outlined, color: ciano),
              title: const Text('Agenda de missões'),
              subtitle: const Text(
                'Veja prazos, missões vencidas e lembretes pendentes.',
              ),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => _abrir(context, AgendaMultiversoTela(api: api)),
            ),
          ),
          const SizedBox(height: 20),
          Text('Acessos', style: tema.titleLarge),
          const SizedBox(height: 8),
          Card(
            child: ListTile(
              leading: const Icon(Icons.groups_outlined, color: ciano),
              title: const Text('Colaboração'),
              subtitle: const Text(
                'Consulte papéis, participantes e convites.',
              ),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => _abrir(
                context,
                _ColaboracaoMultiversoTela(
                  api: api,
                  responderConvite: responderConvite,
                ),
              ),
            ),
          ),
          const SizedBox(height: 20),
          Text('Conteúdo', style: tema.titleLarge),
          const SizedBox(height: 8),
          Card(
            child: ListTile(
              leading: const Icon(
                Icons.collections_bookmark_outlined,
                color: violeta,
              ),
              title: const Text('Acervo de arquivos'),
              subtitle: const Text(
                'Encontre anexos recentes ou explore por realidade.',
              ),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () =>
                  _abrir(context, AcervoMultiversoTela(api: api, vidas: vidas)),
            ),
          ),
          Card(
            child: ListTile(
              leading: const Icon(Icons.bookmarks_outlined, color: violeta),
              title: const Text('Biblioteca privada'),
              subtitle: const Text(
                'Retome os registros salvos na sua biblioteca.',
              ),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => _abrir(
                context,
                BibliotecaMultiversoTela(
                  api: api,
                  usuario: usuarioId,
                  vidas: vidas,
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
