part of 'funcionalidades_usuario.dart';

const _identidades = 'api/autenticacao/identidades';

class AcessoIdentidadesUsuario extends StatelessWidget {
  const AcessoIdentidadesUsuario({super.key, required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => _entrada(
    'Contas vinculadas',
    Icons.link,
    () => _abrirTela<void>(context, _identidadesVinculadas(api)),
  );
}

Widget _identidadesVinculadas(ParallelMeApi api) => _ConsultaUsuario(
  api: api,
  rota: _identidades,
  titulo: 'Contas vinculadas',
  montar: (context, valor, atualizar) => [
    _entrada(
      'Provedores disponíveis',
      Icons.login,
      () => _abrirTela<void>(context, _provedores(api)),
    ),
    _entrada(
      'Histórico de vínculos',
      Icons.history,
      () => _abrirTela<void>(context, _historicoIdentidades(api)),
    ),
    if (lista(valor).isEmpty) const Aviso('Nenhuma conta externa vinculada.'),
    for (final item in lista(valor))
      _entrada(
        item['provedor'] as String,
        Icons.link,
        () async {
          await _abrirTela<void>(
            context,
            _identidade(api, item['id'] as String),
          );
          if (context.mounted) await atualizar();
        },
        subtitulo: horarioFormatado(context, item['vinculadaEm'] as String),
      ),
  ],
);

Widget _provedores(ParallelMeApi api) => _ConsultaUsuario(
  api: api,
  rota: '$_identidades/provedores',
  titulo: 'Provedores de login',
  montar: (context, valor, _) => [
    for (final (codigo, nome) in [('google', 'Google'), ('apple', 'Apple')])
      Card(
        child: ListTile(
          title: Text(nome),
          subtitle: Text(
            objeto(valor)[codigo] == true
                ? 'Disponível na API'
                : 'Indisponível',
          ),
        ),
      ),
  ],
);

Widget _identidade(ParallelMeApi api, String id) => _ConsultaUsuario(
  api: api,
  rota: '$_identidades/$id',
  titulo: 'Detalhe do vínculo',
  montar: (context, valor, _) => [
    PainelCosmos(
      child: _campos(context, objeto(valor), const {
        'provedor': 'Provedor',
        'vinculadaEm': 'Vinculada em',
        'ultimoUsoEm': 'Último uso',
      }),
    ),
    _BotaoUsuario('Desvincular conta', () async {
      final senha = await showDialog<String>(
        context: context,
        builder: (_) => const _ConfirmarSenhaVinculo(),
      );
      if (!context.mounted || senha == null) return;
      await api.gravar('POST', '$_identidades/$id/desvinculacao', {
        'senha': senha,
      });
      if (context.mounted) Navigator.of(context).pop();
    }),
  ],
);

class _ConfirmarSenhaVinculo extends StatefulWidget {
  const _ConfirmarSenhaVinculo();
  @override
  State<_ConfirmarSenhaVinculo> createState() => _ConfirmarSenhaVinculoState();
}

class _ConfirmarSenhaVinculoState extends State<_ConfirmarSenhaVinculo> {
  final _senha = TextEditingController();

  @override
  void dispose() {
    _senha.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AlertDialog(
    title: const Text('Desvincular conta externa'),
    content: TextField(
      controller: _senha,
      obscureText: true,
      maxLength: 128,
      autocorrect: false,
      enableSuggestions: false,
      decoration: const InputDecoration(labelText: 'Senha atual'),
      onChanged: (_) => setState(() {}),
    ),
    actions: [
      TextButton(
        onPressed: () => Navigator.of(context).pop(),
        child: const Text('Voltar'),
      ),
      FilledButton(
        onPressed: _senha.text.isEmpty
            ? null
            : () => Navigator.of(context).pop(_senha.text),
        child: const Text('Desvincular'),
      ),
    ],
  );
}

Widget _historicoIdentidades(ParallelMeApi api) => _ListaUsuario(
  api: api,
  rota: '$_identidades/historico',
  titulo: 'Histórico de vínculos',
  montar: (context, item, _) => PainelCosmos(
    child: _campos(context, item, const {
      'evento': 'Evento',
      'provedor': 'Provedor',
      'dataEvento': 'Data',
    }),
  ),
);

Widget _dispositivosPush(ParallelMeApi api) {
  const rota = 'api/notificacoes/push/dispositivos';
  return _ConsultaUsuario(
    api: api,
    rota: rota,
    titulo: 'Dispositivos de push',
    listaSimples: true,
    montar: (context, valor, atualizar) => [
      for (final item in lista(valor))
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              _campos(context, item, const {
                'dispositivoPushId': 'Dispositivo',
                'registradoEm': 'Registrado em',
              }),
              _BotaoUsuario('Revogar push neste dispositivo', () async {
                final confirmou = await revisarAcao(
                  context,
                  titulo: 'Revisar revogação de push',
                  item: 'Dispositivo selecionado',
                  efeito: 'Este registro deixará de receber notificações push.',
                  confirmar: 'Revogar push',
                  icone: Icons.notifications_off_outlined,
                  dados: [
                    ('Identificador', item['dispositivoPushId'] as String),
                    if (item['registradoEm'] case final String data)
                      ('Registrado em', horarioFormatado(context, data)),
                  ],
                );
                if (!confirmou || !context.mounted) return;
                await api.excluir("$rota/${item['dispositivoPushId']}");
                if (context.mounted) await atualizar();
              }),
            ],
          ),
        ),
    ],
  );
}

class AcessoAceitesUsuario extends StatelessWidget {
  const AcessoAceitesUsuario({super.key, required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => TextButton(
    child: const Text('Histórico de aceites'),
    onPressed: () => _abrirTela<void>(
      context,
      _ListaUsuario(
        api: api,
        rota: 'api/privacidade/politicas/aceites',
        titulo: 'Histórico de aceites',
        montar: (context, item, _) => PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                item['titulo'] as String,
                style: Theme.of(context).textTheme.titleMedium,
              ),
              _campos(context, item, const {
                'tipoPolitica': 'Tipo',
                'versao': 'Versão',
                'aceito': 'Aceito',
                'dataResposta': 'Registrado em',
              }),
            ],
          ),
        ),
      ),
    ),
  );
}

class AtalhosChamadoUsuario extends StatelessWidget {
  const AtalhosChamadoUsuario({
    super.key,
    required this.api,
    required this.rota,
    required this.assunto,
    this.status,
  });
  final ParallelMeApi api;
  final String rota;
  final String assunto;
  final String? status;

  @override
  Widget build(BuildContext context) => Wrap(
    spacing: 8,
    runSpacing: 8,
    children: [
      if (status == 'RESOLVIDO' || status == 'ENCERRADO')
        FilledButton.tonalIcon(
          onPressed: () =>
              _abrirTela<void>(context, _avaliacaoChamado(api, rota, assunto)),
          icon: const Icon(Icons.star_outline_rounded),
          label: const Text('Avaliação do atendimento'),
        ),
      for (final (titulo, tela) in [
        ('Histórico', _historicoChamado(api, rota)),
        ('Prazos', _prazoChamado(api, rota)),
        (
          'Anexos',
          AnexosChamadoTela(api: api, rotaChamado: rota, status: status),
        ),
      ])
        OutlinedButton(
          onPressed: () => _abrirTela<void>(context, tela),
          child: Text(titulo),
        ),
    ],
  );
}

Widget _historicoChamado(ParallelMeApi api, String rota) => _ListaUsuario(
  api: api,
  rota: '$rota/historico',
  titulo: 'Histórico do chamado',
  montar: (context, item, _) => PainelCosmos(
    child: _campos(context, item, const {
      'tipoEvento': 'Evento',
      'statusAnterior': 'Situação anterior',
      'statusNovo': 'Nova situação',
      'dataEvento': 'Data',
    }),
  ),
);

Widget _prazoChamado(ParallelMeApi api, String rota) => _ConsultaUsuario(
  api: api,
  rota: '$rota/prazo',
  titulo: 'Prazos do chamado',
  montar: (context, valor, _) {
    final dados = objeto(valor);
    return [
      PainelCosmos(
        child: _campos(context, dados, const {
          'numeroProtocolo': 'Protocolo',
          'status': 'Situação',
          'respostaAte': 'Prazo de resposta',
          'resolucaoAte': 'Prazo de resolução',
          'respondidoEm': 'Respondido em',
          'resolvidoEm': 'Resolvido em',
          'respostaVencida': 'Resposta vencida',
          'resolucaoVencida': 'Resolução vencida',
        }),
      ),
      if (dados['respostaAte'] == null && dados['resolucaoAte'] == null)
        const Aviso('Ainda não há prazos registrados para este chamado.'),
    ];
  },
);

Widget _avaliacaoChamado(ParallelMeApi api, String rota, String assunto) =>
    _ConsultaUsuario(
      api: api,
      rota: '$rota/avaliacao',
      titulo: 'Avaliação do atendimento',
      montar: (context, valor, atualizar) {
        final dados = objeto(valor);
        return [
          Text(assunto, style: Theme.of(context).textTheme.titleLarge),
          if (dados['avaliacao'] case final Dados avaliacao)
            PainelCosmos(
              child: _campos(context, avaliacao, const {
                'estrelas': 'Estrelas',
                'avaliadoEm': 'Avaliado em',
              }),
            ),
          if (dados['podeAvaliar'] == true) ...[
            const Text('Escolha a nota do atendimento.'),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (var nota = 1; nota <= 5; nota++)
                  _BotaoUsuario(
                    '$nota ${nota == 1 ? 'estrela' : 'estrelas'}',
                    () async {
                      final confirmou = await revisarAcao(
                        context,
                        titulo: 'Revisar avaliação do atendimento',
                        item: assunto,
                        dados: [
                          (
                            'Sua nota',
                            '$nota ${nota == 1 ? 'estrela' : 'estrelas'}',
                          ),
                        ],
                        efeito: 'A nota será registrada para este chamado.',
                        confirmar: 'Enviar avaliação',
                        icone: Icons.star_outline_rounded,
                      );
                      if (!confirmou || !context.mounted) return;
                      await api.gravar('PUT', '$rota/avaliacao', {
                        'estrelas': nota,
                      });
                      if (context.mounted) await atualizar();
                    },
                  ),
              ],
            ),
          ] else if (dados['avaliacao'] == null)
            const Aviso('Este chamado ainda não pode ser avaliado.'),
        ];
      },
    );
