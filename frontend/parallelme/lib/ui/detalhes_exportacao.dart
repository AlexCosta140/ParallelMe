part of 'exportacoes_dados.dart';

class _TipoRegistroExportado {
  const _TipoRegistroExportado(
    this.titulo,
    this.rotulo,
    this.campos, {
    this.chaveTitulo,
    this.chaveData,
    this.chaveTexto,
    this.rotuloTexto = 'Conteúdo',
  });

  final String titulo;
  final String rotulo;
  final String? chaveTitulo;
  final String? chaveData;
  final String? chaveTexto;
  final String rotuloTexto;
  final Map<String, String> campos;

  String nome(Dados registro) {
    final valor = registro[chaveTitulo];
    if (valor is String && valor.trim().isNotEmpty) return valor;
    if (registro['numeroSequencial'] case final int numero) {
      return 'Mensagem $numero';
    }
    return rotulo;
  }

  Object? valorApresentado(BuildContext context, String chave, Object? valor) {
    if (chave.endsWith('Bytes') && valor is num) return formatarBytes(valor);
    if (valor is String &&
        (chave.startsWith('data') ||
            chave.endsWith('Em') ||
            chave == chaveData ||
            chave == 'inicioCiclo' ||
            chave == 'fimCiclo')) {
      return _dataExportada(context, valor);
    }
    return valor;
  }
}

const _tiposExportados = {
  ..._tiposComplementares,
  'agenda-pessoal': _TipoRegistroExportado(
    'Item da agenda',
    'Item',
    {
      'dataInicial': 'Data inicial',
      'horario': 'Horário',
      'fuso': 'Fuso horário',
      'repeticao': 'Repetição',
      'alteradoEm': 'Última alteração',
    },
    chaveTitulo: 'titulo',
    chaveData: 'alteradoEm',
    chaveTexto: 'anotacao',
    rotuloTexto: 'Anotação',
  ),
  'avisos-vistos-agenda': _TipoRegistroExportado(
    'Aviso visto',
    'Aviso',
    {'dia': 'Dia do compromisso', 'vistoEm': 'Visto em'},
    chaveTitulo: 'titulo',
    chaveData: 'vistoEm',
  ),
  'historias': _TipoRegistroExportado(
    'História exportada',
    'História',
    {
      'dataAcontecimento': 'Data do acontecimento',
      'dataCriacao': 'Criação',
      'dataAlteracao': 'Última alteração',
      'visibilidade': 'Código de visibilidade',
      'vidaId': 'Identificador da realidade',
      'historiaId': 'Identificador da história',
    },
    chaveTitulo: 'titulo',
    chaveData: 'dataAcontecimento',
    chaveTexto: 'conteudo',
  ),
  'memorias': _TipoRegistroExportado(
    'Memória exportada',
    'Memória',
    {
      'importancia': 'Importância',
      'origem': 'Código de origem',
      'visibilidade': 'Código de visibilidade',
      'dataCriacao': 'Criação',
      'dataAlteracao': 'Última alteração',
      'vidaId': 'Identificador da realidade',
      'memoriaId': 'Identificador da memória',
    },
    chaveTitulo: 'titulo',
    chaveData: 'dataCriacao',
    chaveTexto: 'conteudo',
  ),
  'conversas': _TipoRegistroExportado(
    'Mensagem exportada da conversa com IA',
    'Mensagem da conversa com IA',
    {
      'numeroSequencial': 'Posição na conversa',
      'dataCriacao': 'Criação',
      'vidaId': 'Identificador da realidade',
      'conversaId': 'Identificador da conversa',
      'mensagemId': 'Identificador da mensagem',
    },
    chaveData: 'dataCriacao',
    chaveTexto: 'conteudo',
    rotuloTexto: 'Mensagem',
  ),
  'suporte': _TipoRegistroExportado(
    'Registro exportado do chamado',
    'Registro de suporte',
    {
      'numeroProtocolo': 'Protocolo',
      'tipo': 'Tipo de registro',
      'dataCriacao': 'Criação',
      'chamadoId': 'Identificador do chamado',
      'mensagemId': 'Identificador da mensagem',
    },
    chaveTitulo: 'assunto',
    chaveData: 'dataCriacao',
    chaveTexto: 'conteudo',
  ),
  'arquivos': _TipoRegistroExportado(
    'Dados exportados do arquivo',
    'Arquivo',
    {
      'contentType': 'Tipo de conteúdo',
      'tamanhoBytes': 'Tamanho',
      'statusArquivo': 'Situação',
      'dataUpload': 'Envio',
      'arquivoId': 'Identificador do arquivo',
    },
    chaveTitulo: 'nomeOriginal',
    chaveData: 'dataUpload',
  ),
  'chats': _TipoRegistroExportado(
    'Mensagem exportada do chat',
    'Mensagem do chat',
    {
      'enviadaEm': 'Envio',
      'vidaId': 'Identificador da realidade',
      'chatId': 'Identificador do chat',
      'mensagemId': 'Identificador da mensagem',
    },
    chaveData: 'enviadaEm',
    chaveTexto: 'texto',
    rotuloTexto: 'Mensagem',
  ),
  'comentarios': _TipoRegistroExportado(
    'Comentário exportado',
    'Comentário',
    {
      'criadoEm': 'Criação',
      'editadoEm': 'Última edição',
      'historiaId': 'Identificador da história',
      'memoriaId': 'Identificador da memória',
      'comentarioId': 'Identificador do comentário',
    },
    chaveData: 'criadoEm',
    chaveTexto: 'texto',
    rotuloTexto: 'Comentário',
  ),
  'notificacoes': _TipoRegistroExportado(
    'Notificação exportada',
    'Notificação',
    {
      'tipo': 'Tipo',
      'lida': 'Lida',
      'arquivada': 'Arquivada',
      'criadaEm': 'Criação',
      'lidaEm': 'Leitura',
      'notificacaoId': 'Identificador da notificação',
    },
    chaveTitulo: 'titulo',
    chaveData: 'criadaEm',
    chaveTexto: 'mensagem',
    rotuloTexto: 'Mensagem',
  ),
  'onboarding': _TipoRegistroExportado(
    'Etapa exportada dos primeiros passos',
    'Etapa dos primeiros passos',
    {
      'versao': 'Versão',
      'status': 'Situação',
      'quantidadeReaberturas': 'Reaberturas',
      'iniciadaEm': 'Início',
      'concluidaEm': 'Conclusão',
      'ignoradaEm': 'Ignorada em',
      'reabertaEm': 'Reabertura',
    },
    chaveTitulo: 'etapa',
    chaveData: 'iniciadaEm',
  ),
  'sessoes': _TipoRegistroExportado(
    'Sessão exportada',
    'Sessão',
    {
      'status': 'Situação',
      'criadaEm': 'Início',
      'ultimaAtividade': 'Última atividade',
      'expiraEm': 'Expiração',
      'encerradaEm': 'Encerramento',
      'sessaoId': 'Identificador da sessão',
    },
    chaveData: 'ultimaAtividade',
    chaveTexto: 'userAgent',
    rotuloTexto: 'Navegador ou aplicativo',
  ),
  'identidades-externas': _TipoRegistroExportado(
    'Vínculo externo exportado',
    'Identidade externa',
    {
      'ativa': 'Vínculo ativo',
      'vinculadaEm': 'Primeiro vínculo',
      'ultimoUsoEm': 'Último uso',
    },
    chaveTitulo: 'provedor',
    chaveData: 'vinculadaEm',
  ),
  'avatares': _TipoRegistroExportado(
    'Registro exportado do avatar',
    'Avatar',
    {
      'estado': 'Situação',
      'consentidoEm': 'Consentimento registrado',
      'expiraEm': 'Expiração',
      'vidaId': 'Identificador da realidade',
      'operacaoId': 'Identificador da operação',
    },
    chaveTitulo: 'estilo',
    chaveData: 'consentidoEm',
  ),
  'missoes': _TipoRegistroExportado(
    'Missão exportada',
    'Missão',
    {
      'prazo': 'Prazo',
      'statusMissao': 'Código da situação',
      'dataCriacao': 'Criação',
      'dataConclusao': 'Conclusão',
      'alternativaOrigemId': 'Identificador da alternativa de origem',
      'missaoId': 'Identificador da missão',
    },
    chaveTitulo: 'titulo',
    chaveData: 'prazo',
    chaveTexto: 'acaoPlanejada',
    rotuloTexto: 'Ação planejada',
  ),
  'etapas-missoes': _TipoRegistroExportado(
    'Etapa exportada da missão',
    'Etapa da missão',
    {
      'ordem': 'Posição na missão',
      'prazo': 'Prazo',
      'criadaEm': 'Criação',
      'concluidaEm': 'Conclusão',
      'missaoId': 'Identificador da missão',
      'etapaId': 'Identificador da etapa',
    },
    chaveTitulo: 'titulo',
    chaveData: 'prazo',
  ),
  'bifurcacoes': _TipoRegistroExportado(
    'Bifurcação exportada',
    'Bifurcação',
    {
      'classificacao': 'Código da classificação',
      'dataCriacao': 'Criação',
      'vidaId': 'Identificador da realidade',
      'bifurcacaoId': 'Identificador da bifurcação',
    },
    chaveTitulo: 'titulo',
    chaveData: 'dataCriacao',
    chaveTexto: 'decisao',
    rotuloTexto: 'Decisão',
  ),
  'alternativas': _TipoRegistroExportado(
    'Alternativa exportada',
    'Alternativa',
    {
      'classificacao': 'Código da classificação',
      'dataCriacao': 'Criação',
      'bifurcacaoId': 'Identificador da bifurcação',
      'alternativaId': 'Identificador da alternativa',
    },
    chaveTitulo: 'titulo',
    chaveData: 'dataCriacao',
    chaveTexto: 'consequencia',
    rotuloTexto: 'Consequência',
  ),
  'colecoes': _TipoRegistroExportado(
    'Coleção exportada',
    'Coleção',
    {
      'alteradaEm': 'Última alteração',
      'vidaId': 'Identificador da realidade',
      'colecaoId': 'Identificador da coleção',
    },
    chaveTitulo: 'nome',
    chaveData: 'alteradaEm',
    chaveTexto: 'descricao',
    rotuloTexto: 'Descrição',
  ),
  'historico-historias': _TipoRegistroExportado(
    'Revisão exportada da história',
    'Revisão da história',
    {
      'versao': 'Versão',
      'dataRegistro': 'Registro da versão',
      'dataAcontecimento': 'Data do acontecimento',
      'visibilidade': 'Código de visibilidade',
      'classificacao': 'Código da classificação',
      'categoriaHistoriaId': 'Identificador da categoria',
      'historiaId': 'Identificador da história',
    },
    chaveTitulo: 'titulo',
    chaveData: 'dataRegistro',
    chaveTexto: 'conteudo',
  ),
  'historico-memorias': _TipoRegistroExportado(
    'Revisão exportada da memória',
    'Revisão da memória',
    {
      'versao': 'Versão',
      'dataRegistro': 'Registro da versão',
      'importancia': 'Importância',
      'origem': 'Código de origem',
      'visibilidade': 'Código de visibilidade',
      'classificacao': 'Código da classificação',
      'categoriaId': 'Identificador da categoria',
      'memoriaId': 'Identificador da memória',
    },
    chaveTitulo: 'titulo',
    chaveData: 'dataRegistro',
    chaveTexto: 'conteudo',
  ),
  'historico-bifurcacoes': _TipoRegistroExportado(
    'Revisão exportada da bifurcação',
    'Revisão da bifurcação',
    {
      'alteradaEm': 'Alteração',
      'revisaoId': 'Identificador da revisão',
      'bifurcacaoId': 'Identificador da bifurcação',
    },
    chaveTitulo: 'titulo',
    chaveData: 'alteradaEm',
    chaveTexto: 'decisao',
    rotuloTexto: 'Decisão',
  ),
  'historico-alternativas': _TipoRegistroExportado(
    'Revisão exportada da alternativa',
    'Revisão da alternativa',
    {
      'classificacao': 'Código da classificação',
      'alteradaEm': 'Alteração',
      'revisaoId': 'Identificador da revisão',
      'alternativaId': 'Identificador da alternativa',
    },
    chaveTitulo: 'titulo',
    chaveData: 'alteradaEm',
    chaveTexto: 'consequencia',
    rotuloTexto: 'Consequência',
  ),
  'marcos': _TipoRegistroExportado(
    'Marco exportado',
    'Marco',
    {
      'dataMarco': 'Data do marco',
      'alteradoEm': 'Última alteração',
      'vidaId': 'Identificador da realidade',
      'marcoId': 'Identificador do marco',
    },
    chaveTitulo: 'titulo',
    chaveData: 'dataMarco',
    chaveTexto: 'descricao',
    rotuloTexto: 'Descrição',
  ),
};

class _RegistroExportado extends StatefulWidget {
  const _RegistroExportado({
    required this.api,
    required this.id,
    required this.tipo,
    required this.registro,
  });

  final ParallelMeApi api;
  final String id;
  final _TipoRegistroExportado tipo;
  final Dados registro;

  @override
  State<_RegistroExportado> createState() => _RegistroExportadoState();
}

class _RegistroExportadoState extends State<_RegistroExportado> {
  late Future<Dados> _autorizacao = _conferirExportacao(widget.api, widget.id);

  @override
  Widget build(BuildContext context) {
    final tipo = widget.tipo;
    final registro = widget.registro;
    final texto = registro[tipo.chaveTexto];
    final campos = {
      for (final campo in tipo.campos.entries)
        if (registro.containsKey(campo.key))
          campo.value: tipo.valorApresentado(
            context,
            campo.key,
            registro[campo.key],
          ),
      for (final campo in registro.entries)
        if (campo.key != tipo.chaveTitulo &&
            campo.key != tipo.chaveTexto &&
            !tipo.campos.containsKey(campo.key))
          campo.key: campo.value,
    };
    return Scaffold(
      appBar: AppBar(title: Text(tipo.titulo)),
      body: Leitura(
        futuro: _autorizacao,
        recarregar: () => setState(
          () => _autorizacao = _conferirExportacao(widget.api, widget.id),
        ),
        montar: (_) => ColunaCentral(
          largura: 760,
          children: [
            Text(
              tipo.nome(registro),
              style: Theme.of(context).textTheme.headlineSmall,
            ),
            if (texto != null) ...[
              const SizedBox(height: 12),
              Text(
                tipo.rotuloTexto,
                style: Theme.of(context).textTheme.titleMedium,
              ),
              const SizedBox(height: 8),
              PainelCosmos(child: _CamposExportados(valor: texto)),
            ],
            if (campos.isNotEmpty) ...[
              const SizedBox(height: 16),
              PainelCosmos(child: _CamposExportados(valor: campos)),
            ],
          ],
        ),
      ),
    );
  }
}

Future<Dados> _conferirExportacao(ParallelMeApi api, String id) async {
  final exportacao = await api.obter('$_rota/${Uri.encodeComponent(id)}');
  if (exportacao['nestaSessao'] != true ||
      exportacao['status'] != 'DISPONIVEL') {
    throw const ApiFalha(
      'A autorização desta exportação expirou ou foi revogada.',
    );
  }
  return exportacao;
}
