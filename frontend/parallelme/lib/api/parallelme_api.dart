import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter/foundation.dart';
import 'package:http/http.dart' as http;

typedef Dados = Map<String, dynamic>;
const versaoAplicativo = String.fromEnvironment(
  'PARALLELME_APP_VERSION',
  defaultValue: '1.0.0',
);

Dados objeto(Object? valor) {
  if (valor is Map<String, dynamic>) return valor;
  throw const ApiFalha('A API retornou uma resposta incompatível.');
}

List<Dados> lista(Object? valor) {
  if (valor is List<dynamic>) return valor.map(objeto).toList();
  throw const ApiFalha('A API retornou uma lista incompatível.');
}

class ApiFalha implements Exception {
  const ApiFalha(this.mensagem, {this.status, this.codigo});

  final String mensagem;
  final int? status;
  final String? codigo;

  @override
  String toString() => mensagem;
}

class Sessao {
  Sessao(Dados dados)
    : acesso = dados['accessToken'] as String? ?? '',
      renovacao = dados['refreshToken'] as String? ?? '',
      exigeTrocaSenha = dados['exigeTrocaSenha'] == true {
    if (dados['sucesso'] != true || acesso.isEmpty || renovacao.isEmpty) {
      throw const ApiFalha('A API não retornou uma sessão válida.');
    }
  }

  final String acesso;
  final String renovacao;
  final bool exigeTrocaSenha;
}

class ParallelMeApi extends ChangeNotifier {
  final http.Client _http = http.Client();
  final Uri? _base = _lerEndereco();
  Sessao? _sessao;
  Sessao? _renovandoSessao;
  Future<Sessao?>? _renovacao;
  int _geracao = 0;
  bool _sessaoExpirada = false;
  String? _avisoAcesso;
  Dados? _preferencias;
  int _versaoPreferencias = 0;

  bool get autenticado => _sessao != null;
  bool get configurada => _base != null;
  bool get sessaoExpirada => _sessaoExpirada;
  String? get avisoAcesso => _avisoAcesso;
  Dados? get preferencias => _preferencias;

  static Uri? _lerEndereco() {
    // const valor = String.fromEnvironment('PARALLELME_API_BASE_URL');
    const valor = 'https://apipm.parallelme.com.br/apipm/';
    final origemWeb =
        kIsWeb && (Uri.base.scheme == 'https' || Uri.base.scheme == 'http');
    final uri = valor.isEmpty && origemWeb
        ? Uri.parse(Uri.base.origin)
        : Uri.tryParse(valor.trim());
    if (uri == null ||
        uri.host.isEmpty ||
        uri.userInfo.isNotEmpty ||
        uri.hasQuery ||
        uri.hasFragment) {
      return null;
    }

    const locais = {'localhost', '127.0.0.1', '::1', '10.0.2.2'};
    if (uri.scheme != 'https' &&
        !(kDebugMode && uri.scheme == 'http' && locais.contains(uri.host))) {
      return null;
    }

    return uri.replace(
      path: uri.path.endsWith('/') ? uri.path : '${uri.path}/',
    );
  }

  Future<Dados> obter(String rota) async => objeto(await consultar(rota));

  Future<Dados> obterConta() async {
    final geracao = _geracao;
    final versao = ++_versaoPreferencias;
    final dados = await obter('api/app/conta');
    if (geracao == _geracao && versao == _versaoPreferencias) {
      _atualizarPreferencias(dados['preferencias'] as Dados?);
    }
    return dados;
  }

  Future<void> salvarPreferencias(Dados alteracoes) async {
    const rota = 'api/usuarios/me/preferencias';
    final geracao = _geracao;
    final atuais = await obter(rota);
    if (geracao != _geracao)
      throw const ApiFalha('Entre novamente para salvar.');
    final novas = {...atuais, ...alteracoes};
    await gravar('PUT', rota, novas);
    if (geracao == _geracao) {
      _versaoPreferencias++;
      _atualizarPreferencias(novas);
    }
  }

  void _atualizarPreferencias(Dados? dados) {
    if (mapEquals(_preferencias, dados)) return;
    _preferencias = dados == null
        ? null
        : Map<String, dynamic>.unmodifiable(dados);
    notifyListeners();
  }

  Future<Object?> consultarStatus(String caminho) =>
      _enviar('GET', 'api/status/$caminho');

  Future<List<Dados>> listar(String rota) async => lista(await consultar(rota));

  Future<Object?> consultar(String rota) => _autenticada('GET', rota);

  Future<Object?> gravar(
    String metodo,
    String rota,
    Dados dados, {
    Duration? limite,
  }) => _autenticada(metodo, rota, dados: dados, limite: limite);

  Future<Object?> excluir(String rota, {String? versao}) {
    final uri = Uri.parse(rota);
    return _autenticada(
      'DELETE',
      versao == null
          ? rota
          : uri
                .replace(
                  queryParameters: {...uri.queryParameters, 'versao': versao},
                )
                .toString(),
    );
  }

  Future<List<Dados>> politicasObrigatorias() async =>
      lista(await _enviar('GET', 'api/privacidade/politicas-obrigatorias'));

  Future<Dados> configuracaoCadastro() async =>
      objeto(await _enviar('GET', 'api/app/cadastro'));

  Future<void> cadastrar(Dados dados) async {
    await _enviar('POST', 'api/usuarios/cadastro', dados: dados);
  }

  Future<void> solicitarCodigo(String email) async {
    await _enviar(
      'POST',
      'api/usuarios/confirmacao-email/solicitar',
      dados: {'email': email},
    );
  }

  Future<void> confirmarEmail(String email, String codigo) async {
    await _enviar(
      'POST',
      'api/usuarios/confirmacao-email',
      dados: {'email': email, 'codigo': codigo},
    );
  }

  Future<void> recuperarSenha(String email) async {
    await _enviar(
      'POST',
      'api/autenticacao/recuperar-senha',
      dados: {'email': email},
    );
  }

  Future<void> redefinirSenha(String token, String senha) async {
    await _enviar(
      'POST',
      'api/autenticacao/redefinir-senha',
      dados: {'token': token, 'novaSenha': senha},
    );
  }

  Future<Sessao> entrar(String email, String senha, String codigo) async {
    final sessao = Sessao(
      objeto(
        await _enviar(
          'POST',
          'api/autenticacao/login',
          dados: {
            'email': email,
            'senha': senha,
            if (codigo.isNotEmpty) 'segundoFator': codigo,
          },
        ),
      ),
    );
    if (!sessao.exigeTrocaSenha) {
      _geracao++;
      _sessao = sessao;
      _sessaoExpirada = false;
      _avisoAcesso = null;
      notifyListeners();
    }
    return sessao;
  }

  Future<void> trocarSenhaObrigatoria(
    Sessao sessao,
    String senhaAtual,
    String novaSenha,
  ) async {
    await _enviar(
      'POST',
      'api/autenticacao/trocar-senha-obrigatoria',
      token: sessao.acesso,
      dados: {'senhaAtual': senhaAtual, 'novaSenha': novaSenha},
    );
  }

  Future<void> sair() => _encerrarApos('api/autenticacao/logout');

  Future<void> sairEmTodosDispositivos() => _encerrarApos(
    'api/autenticacao/logout-todos',
    aviso: 'Todas as sessões foram encerradas.',
  );

  Future<void> alterarSenha(String atual, String nova) => _encerrarApos(
    'api/autenticacao/alterar-senha',
    dados: {'senhaAtual': atual, 'novaSenha': nova},
    aviso: 'Senha alterada. Entre com a nova senha.',
  );

  Future<void> confirmarAlteracaoEmail(
    String email,
    String senha,
    String codigo,
  ) => _encerrarApos(
    'api/usuarios/me/email/confirmar',
    dados: {'novoEmail': email, 'senhaAtual': senha, 'codigo': codigo},
    aviso: 'E-mail alterado. Entre com o novo endereço.',
  );

  Future<void> confirmarEncerramento(String id, String senha) async {
    try {
      await _encerrarApos(
        'api/privacidade/encerramentos/${Uri.encodeComponent(id)}/confirmacao',
        dados: {'senhaAtual': senha, 'confirmoEncerramento': true},
        aviso: 'Sua conta foi encerrada.',
      );
    } on ApiFalha catch (erro) {
      if (erro.status == 403) {
        throw const ApiFalha(
          'Não foi possível confirmar sua identidade. Confira a senha atual.',
        );
      }
      if (erro.codigo == 'ENCERRAMENTO_COM_PENDENCIAS') {
        throw const ApiFalha(
          'A conta tem pendências. Atualize a tela para consultá-las.',
        );
      }
      rethrow;
    }
  }

  Future<void> _encerrarApos(String rota, {Dados? dados, String? aviso}) async {
    if (_sessao == null) return;
    final geracao = _geracao;
    await _autenticada('POST', rota, dados: dados);
    if (_geracao == geracao) _limparSessao(aviso: aviso);
  }

  static const limiteFotoPerfil = 2 * 1024 * 1024;

  Future<Uint8List> baixarConversa(String rota, String formato) {
    final tipo = switch (formato) {
      'pdf' => 'application/pdf',
      'md' => 'text/markdown',
      _ => 'text/plain',
    };
    return _comSessao(rota, (token) async {
      final pedido = http.Request('GET', _endereco(rota))
        ..headers['Accept'] = tipo;
      final resposta = await _transmitir(pedido, token: token);
      if (resposta.statusCode != 200) _lerJson(resposta);
      if (resposta.headers['content-type']?.split(';').first.trim() != tipo ||
          resposta.bodyBytes.isEmpty) {
        throw const ApiFalha('O arquivo da conversa está indisponível.');
      }
      return resposta.bodyBytes;
    });
  }

  Future<Uint8List> baixarExportacao(String id, String secao, int pagina) {
    final rota =
        'api/privacidade/exportacoes/${Uri.encodeComponent(id)}/${Uri.encodeComponent(secao)}?pagina=$pagina';
    return _comSessao(rota, (token) async {
      final pedido = http.Request('GET', _endereco(rota))
        ..headers['Accept'] = 'application/json';
      final resposta = await _transmitir(pedido, token: token);
      if (resposta.statusCode != 200) _lerJson(resposta);
      final tipo = resposta.headers['content-type']
          ?.split(';')
          .first
          .trim()
          .toLowerCase();
      if (resposta.statusCode != 200 ||
          tipo != 'application/json' ||
          resposta.bodyBytes.isEmpty) {
        throw const ApiFalha(
          'A API não retornou um arquivo de exportação válido.',
        );
      }
      return resposta.bodyBytes;
    });
  }

  Future<void> enviarAnexoHistoria(String rota, Uint8List bytes, String nome) =>
      enviarAnexo(rota, bytes, nome);

  Future<void> enviarAnexo(
    String rota,
    Uint8List bytes,
    String nome, {
    String? mensagemId,
  }) async {
    await _comSessao(rota, (token) async {
      final pedido = http.MultipartRequest('PUT', _endereco(rota))
        ..headers['Accept'] = 'application/json'
        ..files.add(
          http.MultipartFile.fromBytes('arquivo', bytes, filename: nome),
        );
      if (mensagemId != null) pedido.fields['mensagemId'] = mensagemId;
      _lerJson(
        await _transmitir(
          pedido,
          token: token,
          limite: const Duration(minutes: 2),
        ),
      );
    });
  }

  Future<Uint8List> baixarArquivoVida(String rotaVida, String arquivoId) =>
      baixarArquivoAutenticado(
        '$rotaVida/arquivos/${Uri.encodeComponent(arquivoId)}',
      );

  Future<Uint8List> baixarArquivoAutenticado(String rota) {
    return _comSessao(rota, (token) async {
      final pedido = http.Request('GET', _endereco(rota))
        ..headers['Accept'] = 'application/octet-stream';
      final resposta = await _transmitir(pedido, token: token);
      if (resposta.statusCode != 200) _lerJson(resposta);
      final tipo = resposta.headers['content-type']
          ?.split(';')
          .first
          .trim()
          .toLowerCase();
      if (resposta.statusCode != 200 ||
          tipo != 'application/octet-stream' ||
          resposta.bodyBytes.isEmpty) {
        throw const ApiFalha('A API não retornou um arquivo válido.');
      }
      return resposta.bodyBytes;
    });
  }

  static const formatosPreviaImagem = {
    'image/png',
    'image/jpeg',
    'image/gif',
    'image/webp',
  };

  Future<Uint8List> visualizarImagemHistoria(String rota) {
    return _comSessao(rota, (token) async {
      final pedido = http.Request('GET', _endereco(rota))
        ..headers['Accept'] = formatosPreviaImagem.join(', ');
      final resposta = await _transmitir(pedido, token: token);
      if (resposta.statusCode != 200) _lerJson(resposta);
      final tipo = resposta.headers['content-type']
          ?.split(';')
          .first
          .trim()
          .toLowerCase();
      if (resposta.statusCode != 200 ||
          !formatosPreviaImagem.contains(tipo) ||
          resposta.bodyBytes.isEmpty) {
        throw const ApiFalha(
          'A API não retornou uma imagem que possa ser visualizada.',
        );
      }
      return resposta.bodyBytes;
    });
  }

  static const formatosPreviaMidia = {
    'audio/wav',
    'audio/mpeg',
    'audio/mp4',
    'video/mp4',
  };

  Future<Uint8List> visualizarMidiaHistoria(String rota, String formato) {
    if (!formatosPreviaMidia.contains(formato)) {
      throw const ApiFalha('Formato de reprodução não suportado.');
    }
    return _comSessao(rota, (token) async {
      final pedido = http.Request('GET', _endereco(rota))
        ..headers['Accept'] = formato;
      final resposta = await _transmitir(pedido, token: token);
      if (resposta.statusCode != 200) _lerJson(resposta);
      final tipo = resposta.headers['content-type']
          ?.split(';')
          .first
          .trim()
          .toLowerCase();
      if (resposta.statusCode != 200 ||
          tipo != formato ||
          resposta.bodyBytes.isEmpty ||
          resposta.bodyBytes.length > 10 * 1024 * 1024) {
        throw const ApiFalha(
          'A API não retornou uma mídia que possa ser reproduzida.',
        );
      }
      return resposta.bodyBytes;
    });
  }

  Future<({Dados? estado, Uint8List? imagem})> obterAvatarPrivado(
    String rota,
  ) => _comSessao(rota, (token) async {
    final pedido = http.Request('GET', _endereco(rota))
      ..headers['Accept'] = 'application/json, image/png';
    final resposta = await _transmitir(pedido, token: token);
    if (resposta.statusCode != 200) _lerJson(resposta);
    final tipo = resposta.headers['content-type']?.split(';').first.trim();
    if (resposta.statusCode == 200 &&
        tipo == 'image/png' &&
        resposta.bodyBytes.isNotEmpty &&
        resposta.bodyBytes.length <= limiteFotoPerfil) {
      return (estado: null, imagem: resposta.bodyBytes);
    }
    if (resposta.statusCode == 200 && tipo == 'application/json') {
      return (estado: objeto(_lerJson(resposta)), imagem: null);
    }
    throw const ApiFalha('A API não retornou uma prévia válida do avatar.');
  });

  Future<void> removerCapaVida(String rotaVida, String versao) async {
    final rota = '$rotaVida/capa';
    await _comSessao(rota, (token) async {
      final pedido = http.Request('DELETE', _endereco(rota))
        ..headers['Accept'] = 'application/json'
        ..headers['If-Match'] = '"$versao"';
      _lerJson(await _transmitir(pedido, token: token));
    });
  }

  Future<Uint8List> obterFotoPerfil(String usuarioId) {
    final rota = 'api/usuarios/${Uri.encodeComponent(usuarioId)}/foto';
    return _comSessao(rota, (token) async {
      final pedido = http.Request('GET', _endereco(rota))
        ..headers['Accept'] = 'image/jpeg, image/png';
      final resposta = await _transmitir(pedido, token: token);
      if (resposta.statusCode != 200) _lerJson(resposta);
      final tipo = resposta.headers['content-type']
          ?.split(';')
          .first
          .trim()
          .toLowerCase();
      if ((tipo != 'image/jpeg' && tipo != 'image/png') ||
          resposta.bodyBytes.isEmpty ||
          resposta.bodyBytes.length > limiteFotoPerfil) {
        throw const ApiFalha('A API não retornou uma foto de perfil válida.');
      }
      return resposta.bodyBytes;
    });
  }

  Future<void> salvarFotoPerfil(Uint8List bytes, {required bool png}) async {
    const rota = 'api/usuarios/me/foto';
    if (bytes.isEmpty || bytes.length > limiteFotoPerfil) {
      throw const ApiFalha('Selecione uma imagem PNG ou JPEG de até 2 MB.');
    }
    await _comSessao(rota, (token) async {
      final pedido = http.MultipartRequest('PUT', _endereco(rota))
        ..headers['Accept'] = 'application/json'
        ..files.add(
          http.MultipartFile.fromBytes(
            'arquivo',
            bytes,
            filename: png ? 'perfil.png' : 'perfil.jpg',
          ),
        );
      _lerJson(await _transmitir(pedido, token: token));
    });
  }

  Future<Object?> _autenticada(
    String metodo,
    String rota, {
    Dados? dados,
    Duration? limite,
  }) => _comSessao(
    rota,
    (token) =>
        _enviar(metodo, rota, dados: dados, token: token, limite: limite),
  );

  bool _exigeRenovacao(ApiFalha erro, String rota) =>
      erro.status == 401 &&
      erro.codigo != 'REAUTENTICACAO_FALHOU' &&
      !(erro.codigo == 'AUTENTICACAO_INVALIDA' &&
          (rota.startsWith('api/autenticacao/dois-fatores/') ||
              (rota.startsWith('api/autenticacao/identidades/') &&
                  rota.endsWith('/desvinculacao'))));

  Future<T> _comSessao<T>(
    String rota,
    Future<T> Function(String token) enviar,
  ) async {
    final anterior = _sessao;
    if (anterior == null) throw const ApiFalha('Entre para continuar.');
    final geracao = _geracao;
    try {
      return await enviar(anterior.acesso);
    } on ApiFalha catch (erro) {
      if (!_exigeRenovacao(erro, rota) || geracao != _geracao) rethrow;
      final atual = await _atualizarSessao(anterior);
      if (atual == null || geracao != _geracao) {
        throw const ApiFalha('Sua sessão expirou. Entre novamente.');
      }
      try {
        return await enviar(atual.acesso);
      } on ApiFalha catch (erro) {
        if (_exigeRenovacao(erro, rota) && identical(_sessao, atual))
          _limparSessao(expirada: true);
        rethrow;
      }
    }
  }

  Future<Sessao?> _atualizarSessao(Sessao anterior) async {
    // Uma renovação por sessão evita reapresentar um refresh token rotacionado.
    if (!identical(_sessao, anterior)) return _sessao;
    if (identical(_renovandoSessao, anterior)) return _renovacao!;

    _renovandoSessao = anterior;
    final futuro = _renovar(anterior);
    _renovacao = futuro;
    try {
      return await futuro;
    } finally {
      if (identical(_renovacao, futuro)) {
        _renovandoSessao = null;
        _renovacao = null;
      }
    }
  }

  Future<Sessao?> _renovar(Sessao anterior) async {
    try {
      final nova = Sessao(
        objeto(
          await _enviar(
            'POST',
            'api/autenticacao/renovar',
            dados: {'refreshToken': anterior.renovacao},
          ),
        ),
      );
      if (!identical(_sessao, anterior)) return null;
      if (nova.exigeTrocaSenha) {
        _limparSessao(expirada: true);
        return null;
      }
      _sessao = nova;
      return nova;
    } on ApiFalha catch (erro) {
      if (erro.status != 401 && erro.status != 400) rethrow;
      if (identical(_sessao, anterior)) _limparSessao(expirada: true);
      return null;
    }
  }

  void _limparSessao({bool expirada = false, String? aviso}) {
    if (_sessao == null) return;
    _geracao++;
    _sessao = null;
    _sessaoExpirada = expirada;
    _avisoAcesso = aviso;
    _preferencias = null;
    notifyListeners();
  }

  Future<Object?> _enviar(
    String metodo,
    String rota, {
    Dados? dados,
    String? token,
    Duration? limite,
  }) async {
    final pedido = http.Request(metodo, _endereco(rota))
      ..headers['Accept'] = 'application/json';
    if (dados != null) {
      pedido.headers['Content-Type'] = 'application/json; charset=utf-8';
      pedido.body = jsonEncode(dados);
    }
    return _lerJson(await _transmitir(pedido, token: token, limite: limite));
  }

  Uri _endereco(String rota) {
    final base = _base;
    if (base == null) {
      throw const ApiFalha(
        'Configure PARALLELME_API_BASE_URL com o endereço HTTPS da API.',
      );
    }
    return base.resolve(rota);
  }

  Future<http.Response> _transmitir(
    http.BaseRequest pedido, {
    String? token,
    Duration? limite,
  }) async {
    pedido.followRedirects = false;
    if (token != null) pedido.headers['Authorization'] = 'Bearer $token';
    try {
      return await _http
          .send(pedido)
          .then(http.Response.fromStream)
          .timeout(limite ?? const Duration(seconds: 20));
    } on TimeoutException {
      throw const ApiFalha('A API demorou a responder. Tente novamente.');
    } on http.ClientException {
      throw const ApiFalha('Não foi possível conectar à API.');
    }
  }

  Object? _lerJson(http.Response resposta) {
    final status = resposta.statusCode;
    Object? resultado;
    try {
      if (resposta.bodyBytes.isNotEmpty) {
        resultado = jsonDecode(utf8.decode(resposta.bodyBytes));
      }
    } on FormatException {
      if (status >= 200 && status < 300) {
        throw const ApiFalha('A API retornou um formato inesperado.');
      }
    }
    if (status >= 200 && status < 300) return resultado;

    final falha = resultado is Dados ? resultado : <String, dynamic>{};
    final codigo = (falha['codigo'] ?? falha['code']) as String?;
    final mensagem = switch (codigo) {
      'CONFIRMACAO_EMAIL_INVALIDA' => 'O código é inválido ou expirou.',
      'RECUPERACAO_SENHA_INVALIDA' =>
        'O código de recuperação é inválido ou expirou.',
      'FOTO_PERFIL_INVALIDA' =>
        'Use uma imagem PNG ou JPEG de até 2 MB e 4096 pixels por lado.',
      'CADASTRO_TOTP_INDISPONIVEL' =>
        'A configuração mudou ou expirou. Atualize a tela para continuar.',
      'REAUTENTICACAO_FALHOU' =>
        'Não foi possível confirmar sua identidade. Confira a senha atual e tente novamente.',
      'ALTERACAO_EMAIL_INVALIDA' =>
        'Não foi possível confirmar o novo e-mail. Confira o código e o endereço informado.',
      'VIDA_LIMITE_ATINGIDO' => 'Você atingiu o limite de realidades da conta.',
      'VIDA_CAPACIDADE_INDISPONIVEL' =>
        'A capacidade da conta está indisponível agora.',
      'VIDA_CATEGORIA_INDISPONIVEL' =>
        'A categoria selecionada está indisponível. Escolha outra categoria.',
      'VIDA_INATIVA' => 'Reative a realidade para editar seus dados.',
      'AVATAR_PROVEDOR_INDISPONIVEL' =>
        'A geração de avatares está indisponível.',
      'AVATAR_GERACAO_FALHOU' =>
        'A geração falhou. Consulte a galeria antes de iniciar outro pedido.',
      'AVATAR_ESTADO_FOTO_OU_LIMITE_INCOMPATIVEL' =>
        'Confira sua foto de perfil e o limite de avatares ativos.',
      'CHAT_DADOS_INVALIDOS' =>
        'Confira se as pessoas escolhidas ainda participam da realidade.',
      'CHAT_ESTADO_INCOMPATIVEL' =>
        'O chat mudou. Atualize a tela e confira os participantes.',
      'VIDA_NOME_CONFIRMACAO_INVALIDO' =>
        'O nome informado não corresponde ao nome atual da realidade.',
      'VIDA_EXCLUSAO_JA_SOLICITADA' => 'Esta realidade já está na lixeira.',
      'VIDA_PRAZO_RECUPERACAO_EXPIRADO' =>
        'O prazo para recuperar esta realidade terminou.',
      'VIDA_RECUPERACAO_NAO_PERMITIDA' =>
        'Esta realidade já mudou de estado. Atualize a lixeira.',
      'PESQUISA_FILTROS_INVALIDOS' =>
        'Informe uma palavra-chave com pelo menos dois caracteres e revise o período.',
      'CONVITES_LIMITE_ATINGIDO' =>
        'Esta realidade atingiu o limite de convites pendentes.',
      'CONVITE_AGUARDAR_REENVIO' =>
        'Aguarde o intervalo de reenvio para este endereço.',
      'CONVITE_PARTICIPACAO_EXISTENTE' =>
        'Já existe uma participação ativa para esta conta na realidade.',
      'PARTICIPANTE_OPERACAO_NAO_PERMITIDA' =>
        'Seu papel nesta realidade não permite esta operação.',
      'PARTICIPANTE_CONFLITO' =>
        'O acesso do participante mudou ou a realidade está indisponível para edição. Atualize a lista.',
      'TRANSFERENCIA_PENDENTE' =>
        'Já existe uma transferência pendente para esta realidade.',
      'TRANSFERENCIA_LIMITE_ATINGIDO' =>
        'A conta do destinatário precisa ter uma vaga própria disponível para aceitar.',
      'TRANSFERENCIA_CAPACIDADE_INDISPONIVEL' =>
        'A API não conseguiu consultar a capacidade da conta. Tente mais tarde.',
      'VIDA_VERSAO_DESATUALIZADA' ||
      'HISTORIA_VERSAO_DESATUALIZADA' ||
      'MEMORIA_VERSAO_DESATUALIZADA' ||
      'MISSAO_VERSAO_DESATUALIZADA' ||
      'SIMULACAO_VERSAO_DESATUALIZADA' =>
        'Este registro foi alterado. Feche e abra o item para ver a versão atual.',
      'SIMULACAO_VINCULADA_A_MISSAO' =>
        'Uma missão está vinculada a esta decisão. O registro foi preservado.',
      'MISSAO_FINALIZADA' || 'MISSAO_TRANSICAO_INVALIDA' =>
        'O status atual da missão não permite esta alteração. Atualize para consultar a situação.',
      'LEMBRETE_DATA_ESTADO_OU_VERSAO_INCOMPATIVEL' =>
        'Confira se a missão está ativa, se o horário é futuro e se o lembrete ainda está pendente. Atualize a lista antes de tentar novamente.',
      'IA_CHAVE_OPENAI_AUSENTE' =>
        'Configure a chave da OpenAI no servidor antes de ativar a IA real.',
      'IA_MODO_PAINEL_INDISPONIVEL' =>
        'O controle precisa estar instalado e ativo no banco de Produção.',
      'IA_MODO_APENAS_PRODUCAO' =>
        'A alteração pelo painel está disponível no ambiente de Produção.',
      'IA_MODO_INVALIDO' =>
        'Selecione um modo e revise o motivo da alteração.',
      'CONVERSA_MODO_ALTERADO' =>
        'O modo da conversa mudou. Confira o modo atual antes de tentar novamente.',
      'IA_SIMULACAO_LOCAL_DESATIVADA' =>
        'As conversas simuladas estão indisponíveis neste momento.',
      'IA_CONFIGURACAO_INVALIDA' =>
        'Confira se o provedor e os modelos estão ativos e se os limites são válidos.',
      'IA_CONFIGURACAO_DESATUALIZADA' =>
        'A configuração foi alterada. Volte à lista e atualize antes de editar novamente.',
      'SUPORTE_ANEXO_INVALIDO' =>
        'Confira o nome e o tamanho do arquivo e tente novamente.',
      'SUPORTE_ANEXO_CONFLITO' =>
        'O arquivo mudou desde o primeiro envio. Escolha-o novamente.',
      'SUPORTE_CHAMADO_FINALIZADO' =>
        'O status atual do chamado impede o envio deste anexo.',
      'SUPORTE_LIMITE_ANEXOS' =>
        'Este chamado atingiu o limite de anexos.',
      'SUPORTE_ATENDIMENTO_VAZIO' =>
        'Escreva uma mensagem ou selecione um novo status para registrar o atendimento.',
      'SUPORTE_TRANSICAO_INVALIDA' =>
        'O status escolhido não pode ser aplicado a este chamado.',
      'CREDITOS_IA_INSUFICIENTES' =>
        'O saldo de créditos da conta é insuficiente para esta operação.',
      'IA_INDISPONIVEL' =>
        'A configuração de IA desta conta está indisponível.',
      'GERACAO_IA_FALHOU' => 'A API não conseguiu gerar uma resposta.',
      'GERACAO_IA_INTERROMPIDA' => 'A geração foi interrompida.',
      'GERACAO_IA_JA_FINALIZADA' =>
        'A geração já foi finalizada. Atualize a conversa.',
      'CONVERSA_ANEXO_APENAS_SIMULACAO' =>
        'O envio de anexos exige a simulação local.',
      'CONVERSA_COTA_ANEXO_INSUFICIENTE' =>
        'Sua conta está sem espaço disponível para este anexo.',
      'CONVERSA_PDF_TEXTO_INDISPONIVEL' =>
        'Não foi possível extrair o texto deste PDF.',
      'CONVERSA_ANEXO_INVALIDO' =>
        'Escolha um arquivo PNG, JPEG ou PDF válido de até 1 MiB.',
      'CONVERSA_TEXTO_COM_ANEXO_LONGO' =>
        'Use até 3.900 caracteres na mensagem com anexo.',
      'CONVERSA_OPERACAO_EM_CONFLITO' =>
        'Outra geração está em andamento ou o pedido já mudou. Confira o histórico da conversa.',
      'IA_PERSONALIDADE_INVALIDA' =>
        'Escolha uma personalidade disponível e revise o estilo informado.',
      _ => switch (status) {
        401 =>
          falha['mensagem'] as String? ??
              'Confira suas credenciais e tente novamente.',
        403 => 'Você não tem permissão para esta ação.',
        404 => 'O recurso solicitado não está disponível.',
        409 => 'Os dados mudaram. Atualize a tela e tente novamente.',
        429 => 'Muitas solicitações. Aguarde antes de tentar novamente.',
        400 =>
          (falha['mensagem'] ?? falha['detail']) as String? ??
              'Confira os dados informados e tente novamente.',
        _ => 'A API está indisponível no momento.',
      },
    };
    throw ApiFalha(mensagem, status: status, codigo: codigo);
  }

  @override
  void dispose() {
    _http.close();
    super.dispose();
  }
}
