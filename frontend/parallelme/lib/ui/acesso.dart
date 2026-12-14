import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';

class EntradaFrame extends StatelessWidget {
  const EntradaFrame({
    super.key,
    required this.titulo,
    required this.child,
    this.voltar = false,
  });

  final String titulo;
  final Widget child;
  final bool voltar;

  @override
  Widget build(BuildContext context) => Scaffold(
    body: SafeArea(
      child: LayoutBuilder(
        builder: (context, dimensoes) {
          final ampla = dimensoes.maxWidth >= 900;
          final formulario = Center(
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 465),
              child: Padding(
                padding: const EdgeInsets.symmetric(
                  horizontal: 23,
                  vertical: 28,
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    if (voltar)
                      Align(
                        alignment: Alignment.centerLeft,
                        child: TextButton.icon(
                          onPressed: () => Navigator.maybePop(context),
                          icon: const Icon(Icons.arrow_back_rounded),
                          label: const Text('Voltar'),
                        ),
                      ),
                    if (!ampla) ...[
                      const MarcaParallelMe(),
                      const SizedBox(height: 22),
                      const SizedBox(height: 112, child: ArteOrbital()),
                    ],
                    const SizedBox(height: 12),
                    Text(
                      titulo,
                      style: Theme.of(context).textTheme.headlineMedium,
                    ),
                    const SizedBox(height: 24),
                    child,
                  ],
                ),
              ),
            ),
          );
          if (!ampla) return SingleChildScrollView(child: formulario);
          return Row(
            children: [
              Expanded(
                child: Container(
                  margin: const EdgeInsets.all(20),
                  clipBehavior: Clip.antiAlias,
                  decoration: BoxDecoration(
                    color: const Color(0xFF070C1D),
                    borderRadius: BorderRadius.circular(26),
                    border: Border.all(color: borda),
                  ),
                  child: Stack(
                    fit: StackFit.expand,
                    children: [
                      const ArteOrbital(alinhamento: Alignment(0, -.12)),
                      const Positioned(
                        left: 34,
                        top: 34,
                        child: MarcaParallelMe(),
                      ),
                      Align(
                        alignment: Alignment.bottomLeft,
                        child: Padding(
                          padding: const EdgeInsets.all(36),
                          child: Text(
                            'Uma vida.\nInfinitas possibilidades.',
                            style: Theme.of(context).textTheme.headlineMedium,
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
              Expanded(child: SingleChildScrollView(child: formulario)),
            ],
          );
        },
      ),
    ),
  );
}

class AcessoTela extends StatefulWidget {
  const AcessoTela({
    super.key,
    required this.api,
    this.sessaoExpirada = false,
    this.avisoAcesso,
  });
  final ParallelMeApi api;
  final bool sessaoExpirada;
  final String? avisoAcesso;

  @override
  State<AcessoTela> createState() => _AcessoTelaState();
}

class _AcessoTelaState extends State<AcessoTela> {
  final _form = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _senha = TextEditingController();
  final _codigo = TextEditingController();
  final _novaSenha = TextEditingController();
  bool _ocupado = false;
  bool _segundoFator = false;
  bool _mostrarSenha = false;
  Sessao? _troca;
  String? _erro;
  String? _aviso;

  Future<void> _entrar() async {
    if (_ocupado || !widget.api.configurada || !_form.currentState!.validate())
      return;
    setState(() {
      _ocupado = true;
      _erro = null;
      _aviso = null;
    });
    try {
      if (_troca case final troca?) {
        await widget.api.trocarSenhaObrigatoria(
          troca,
          _senha.text,
          _novaSenha.text,
        );
        if (!mounted) return;
        setState(() {
          _troca = null;
          _senha.clear();
          _novaSenha.clear();
          _codigo.clear();
          _segundoFator = false;
          _aviso = 'Senha atualizada. Entre com a nova senha.';
        });
        return;
      }
      final sessao = await widget.api.entrar(
        _email.text.trim(),
        _senha.text,
        _codigo.text.trim(),
      );
      if (mounted && sessao.exigeTrocaSenha) setState(() => _troca = sessao);
    } catch (erro) {
      if (!mounted) return;
      setState(() {
        if (erro is ApiFalha && erro.codigo == 'SEGUNDO_FATOR_OBRIGATORIO') {
          _segundoFator = true;
        }
        _erro = erroVisivel(erro);
      });
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _cadastro() async {
    final email = await Navigator.of(context).push<String>(
      MaterialPageRoute(builder: (_) => CadastroTela(api: widget.api)),
    );
    if (mounted && email != null) {
      setState(() {
        _email.text = email;
        _aviso = 'E-mail confirmado. Você já pode entrar.';
      });
    }
  }

  Future<void> _confirmar() async {
    final email = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) =>
            ConfirmacaoTela(api: widget.api, email: _email.text.trim()),
      ),
    );
    if (mounted && email != null) {
      setState(() {
        _email.text = email;
        _aviso = 'E-mail confirmado. Você já pode entrar.';
      });
    }
  }

  @override
  void dispose() {
    _email.dispose();
    _senha.dispose();
    _codigo.dispose();
    _novaSenha.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final emTroca = _troca != null;
    return EntradaFrame(
      titulo: emTroca ? 'Atualize sua senha' : 'Acesse seu multiverso',
      child: AutofillGroup(
        child: Form(
          key: _form,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (!widget.api.configurada) ...[
                const Aviso(
                  'Informe o endereço da API em PARALLELME_API_BASE_URL.',
                  erro: true,
                ),
                const SizedBox(height: 16),
              ],
              if (_aviso != null ||
                  widget.avisoAcesso != null ||
                  widget.sessaoExpirada) ...[
                Aviso(
                  _aviso ??
                      widget.avisoAcesso ??
                      'Sua sessão expirou. Entre novamente.',
                ),
                const SizedBox(height: 16),
              ],
              if (!emTroca) ...[
                TextFormField(
                  controller: _email,
                  enabled: !_ocupado,
                  validator: _validarEmail,
                  keyboardType: TextInputType.emailAddress,
                  textInputAction: TextInputAction.next,
                  autofillHints: const [AutofillHints.email],
                  onChanged: (_) {
                    if (!_segundoFator) return;
                    setState(() {
                      _segundoFator = false;
                      _codigo.clear();
                      _erro = null;
                    });
                  },
                  decoration: const InputDecoration(
                    labelText: 'E-mail',
                    prefixIcon: Icon(Icons.mail_outline_rounded),
                  ),
                ),
                const SizedBox(height: 14),
              ],
              TextFormField(
                controller: _senha,
                enabled: !_ocupado,
                validator: obrigatorio,
                obscureText: !_mostrarSenha,
                autofillHints: const [AutofillHints.password],
                decoration: InputDecoration(
                  labelText: emTroca ? 'Senha atual' : 'Senha',
                  prefixIcon: const Icon(Icons.lock_outline_rounded),
                  suffixIcon: IconButton(
                    tooltip: _mostrarSenha ? 'Ocultar senha' : 'Mostrar senha',
                    onPressed: () =>
                        setState(() => _mostrarSenha = !_mostrarSenha),
                    icon: Icon(
                      _mostrarSenha
                          ? Icons.visibility_off_outlined
                          : Icons.visibility_outlined,
                    ),
                  ),
                ),
                onFieldSubmitted: (_) {
                  if (!_ocupado && !emTroca && !_segundoFator) _entrar();
                },
              ),
              if (emTroca) ...[
                const SizedBox(height: 14),
                TextFormField(
                  controller: _novaSenha,
                  enabled: !_ocupado,
                  validator: obrigatorio,
                  obscureText: true,
                  autofillHints: const [AutofillHints.newPassword],
                  decoration: const InputDecoration(labelText: 'Nova senha'),
                ),
              ] else if (_segundoFator) ...[
                const SizedBox(height: 14),
                TextFormField(
                  controller: _codigo,
                  enabled: !_ocupado,
                  validator: (valor) =>
                      RegExp(
                        r'^(?:[0-9]{6}|[A-Fa-f0-9]{32})$',
                      ).hasMatch(valor?.trim() ?? '')
                      ? null
                      : 'Informe seis dígitos ou um código de recuperação válido.',
                  autofillHints: const [AutofillHints.oneTimeCode],
                  decoration: const InputDecoration(
                    labelText: 'Código do autenticador ou de recuperação',
                  ),
                  onFieldSubmitted: (_) {
                    if (!_ocupado) _entrar();
                  },
                ),
              ],
              if (_erro != null) ...[
                const SizedBox(height: 14),
                Aviso(_erro!, erro: true),
              ],
              const SizedBox(height: 20),
              AcaoPrincipal(
                emTroca ? 'Salvar nova senha' : 'Entrar',
                acao: widget.api.configurada ? _entrar : null,
                ocupado: _ocupado,
              ),
              if (!emTroca) ...[
                const SizedBox(height: 12),
                OutlinedButton(
                  onPressed: _ocupado || !widget.api.configurada
                      ? null
                      : _cadastro,
                  child: const Text('Criar conta'),
                ),
                Wrap(
                  alignment: WrapAlignment.center,
                  children: [
                    TextButton(
                      onPressed: _ocupado || !widget.api.configurada
                          ? null
                          : _confirmar,
                      child: const Text('Confirmar e-mail'),
                    ),
                    TextButton(
                      onPressed: _ocupado || !widget.api.configurada
                          ? null
                          : () => Navigator.push<void>(
                              context,
                              MaterialPageRoute(
                                builder: (_) => RecuperacaoTela(
                                  api: widget.api,
                                  email: _email.text,
                                ),
                              ),
                            ),
                      child: const Text('Esqueci a senha'),
                    ),
                  ],
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

String? _validarEmail(String? valor) {
  if (obrigatorio(valor) != null) return 'Informe o e-mail.';
  return RegExp(r'^[^\s@]+@[^\s@]+$').hasMatch(valor!.trim())
      ? null
      : 'Informe um e-mail válido.';
}

class CadastroTela extends StatefulWidget {
  const CadastroTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<CadastroTela> createState() => _CadastroTelaState();
}

class _CadastroTelaState extends State<CadastroTela> {
  final _form = GlobalKey<FormState>();
  final _nome = TextEditingController();
  final _sobrenome = TextEditingController();
  final _email = TextEditingController();
  final _senha = TextEditingController();
  final _confirmacao = TextEditingController();
  final Set<String> _aceitos = {};
  late Future<Dados> _config;
  DateTime? _nascimento;
  bool _ocupado = false;
  String? _erro;

  @override
  void initState() {
    super.initState();
    _config = widget.api.configuracaoCadastro();
  }

  Future<void> _selecionarData(int idadeMinima) async {
    final hoje = DateTime.now();
    final anoLimite = hoje.year - idadeMinima;
    final dia = hoje.day
        .clamp(1, DateUtils.getDaysInMonth(anoLimite, hoje.month))
        .toInt();
    final limite = DateTime(anoLimite, hoje.month, dia);
    final data = await showDatePicker(
      context: context,
      firstDate: DateTime(hoje.year - 150),
      initialDate: _nascimento ?? DateTime(anoLimite - 7),
      lastDate: limite,
      helpText: 'Data de nascimento',
    );
    if (mounted && data != null) setState(() => _nascimento = data);
  }

  Future<void> _cadastrar(List<Dados> documentos) async {
    if (_ocupado || !_form.currentState!.validate()) return;
    if (_nascimento == null ||
        documentos.any(
          (doc) => !_aceitos.contains(doc['politicaPrivacidadeId']),
        )) {
      setState(
        () => _erro =
            'Informe a data de nascimento e confirme os documentos obrigatórios.',
      );
      return;
    }
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    final email = _email.text.trim();
    try {
      await widget.api.cadastrar({
        'nome': _nome.text.trim(),
        'sobrenome': _sobrenome.text.trim(),
        'email': email,
        'dataNascimento': diaIso(_nascimento!),
        'senha': _senha.text,
        'politicasAceitas': documentos
            .map((d) => d['politicaPrivacidadeId'])
            .toList(),
        'origem': 'CADASTRO',
        'versaoAplicativo': versaoAplicativo,
      });
      if (!mounted) return;
      _senha.clear();
      _confirmacao.clear();
      final confirmado = await Navigator.push<String>(
        context,
        MaterialPageRoute(
          builder: (_) => ConfirmacaoTela(api: widget.api, email: email),
        ),
      );
      if (mounted && confirmado != null) Navigator.pop(context, confirmado);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  void dispose() {
    for (final controller in [
      _nome,
      _sobrenome,
      _email,
      _senha,
      _confirmacao,
    ]) {
      controller.dispose();
    }
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => EntradaFrame(
    titulo: 'Crie sua conta',
    voltar: true,
    child: FutureBuilder<Dados>(
      future: _config,
      builder: (context, estado) {
        if (estado.connectionState != ConnectionState.done) {
          return const Center(child: CircularProgressIndicator());
        }
        if (estado.hasError)
          return Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Aviso(erroVisivel(estado.error), erro: true),
              const SizedBox(height: 15),
              AcaoPrincipal(
                'Tentar novamente',
                acao: () =>
                    setState(() => _config = widget.api.configuracaoCadastro()),
              ),
            ],
          );
        final config = estado.requireData;
        final documentos = lista(config['politicasObrigatorias']);
        final tipos = documentos.map((d) => d['tipoPolitica']).toSet();
        if (!tipos.containsAll(['TERMOS_USO', 'PRIVACIDADE'])) {
          return const Aviso(
            'Cadastro temporariamente indisponível. Os documentos obrigatórios ainda precisam ser publicados.',
            erro: true,
          );
        }
        final regra = objeto(config['senha']);
        final minimo = regra['minimo'] as int;
        final maximo = regra['maximo'] as int;
        final idade = config['idadeMinima'] as int;
        final requisitos = [
          if (regra['exigeMaiuscula'] == true) 'maiúscula',
          if (regra['exigeMinuscula'] == true) 'minúscula',
          if (regra['exigeNumero'] == true) 'número',
          if (regra['exigeEspecial'] == true) 'símbolo',
        ];
        return Form(
          key: _form,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              _campo(_nome, 'Nome', 100),
              const SizedBox(height: 12),
              _campo(_sobrenome, 'Sobrenome', 150),
              const SizedBox(height: 12),
              TextFormField(
                controller: _email,
                enabled: !_ocupado,
                validator: _validarEmail,
                maxLength: 320,
                keyboardType: TextInputType.emailAddress,
                autofillHints: const [AutofillHints.email],
                decoration: const InputDecoration(
                  labelText: 'E-mail',
                  counterText: '',
                ),
              ),
              const SizedBox(height: 12),
              OutlinedButton.icon(
                onPressed: _ocupado ? null : () => _selecionarData(idade),
                icon: const Icon(Icons.cake_outlined),
                label: Text(
                  _nascimento == null
                      ? 'Data de nascimento'
                      : 'Nascimento · ${MaterialLocalizations.of(context).formatCompactDate(_nascimento!)}',
                ),
              ),
              Text(
                'Idade mínima de $idade anos',
                style: Theme.of(context).textTheme.bodySmall,
              ),
              const SizedBox(height: 14),
              _campo(
                _senha,
                'Senha',
                maximo,
                senha: true,
                validar: (text) {
                  if (text == null || text.length < minimo)
                    return 'Use pelo menos $minimo caracteres.';
                  return null;
                },
              ),
              Text(
                'De $minimo a $maximo caracteres${requisitos.isEmpty ? '' : ', com ${requisitos.join(', ')}'}.',
                style: Theme.of(context).textTheme.bodySmall,
              ),
              const SizedBox(height: 12),
              _campo(
                _confirmacao,
                'Confirme a senha',
                maximo,
                senha: true,
                validar: (text) => text == _senha.text
                    ? obrigatorio(text)
                    : 'As senhas precisam ser iguais.',
              ),
              const SizedBox(height: 18),
              for (final doc in documentos)
                Padding(
                  padding: const EdgeInsets.only(bottom: 8),
                  child: Card(
                    child: Column(
                      children: [
                        CheckboxListTile(
                          title: Text('Aceito ${doc['titulo']}'),
                          value: _aceitos.contains(
                            doc['politicaPrivacidadeId'],
                          ),
                          onChanged: _ocupado
                              ? null
                              : (sim) => setState(() {
                                  final id =
                                      doc['politicaPrivacidadeId'] as String;
                                  if (sim == true) {
                                    _aceitos.add(id);
                                  } else {
                                    _aceitos.remove(id);
                                  }
                                }),
                        ),
                        TextButton(
                          onPressed: () => lerPolitica(context, doc),
                          child: const Text('Ler documento'),
                        ),
                      ],
                    ),
                  ),
                ),
              if (_erro != null) ...[
                Aviso(_erro!, erro: true),
                const SizedBox(height: 14),
              ],
              AcaoPrincipal(
                'Criar minha conta',
                acao: () => _cadastrar(documentos),
                ocupado: _ocupado,
              ),
            ],
          ),
        );
      },
    ),
  );

  Widget _campo(
    TextEditingController controller,
    String rotulo,
    int limite, {
    bool senha = false,
    FormFieldValidator<String>? validar,
  }) => TextFormField(
    controller: controller,
    enabled: !_ocupado,
    validator: validar ?? obrigatorio,
    maxLength: limite,
    obscureText: senha,
    textInputAction: TextInputAction.next,
    decoration: InputDecoration(labelText: rotulo, counterText: ''),
  );
}

Future<void> lerPolitica(BuildContext context, Dados doc) => showDialog<void>(
  context: context,
  builder: (context) => AlertDialog(
    title: Text(doc['titulo'] as String),
    content: ConstrainedBox(
      constraints: const BoxConstraints(maxWidth: 620),
      child: SingleChildScrollView(
        child: SelectableText(doc['conteudo'] as String),
      ),
    ),
    actions: [
      TextButton(
        onPressed: () => Navigator.pop(context),
        child: const Text('Fechar'),
      ),
    ],
  ),
);

class ConfirmacaoTela extends StatefulWidget {
  const ConfirmacaoTela({super.key, required this.api, required this.email});
  final ParallelMeApi api;
  final String email;

  @override
  State<ConfirmacaoTela> createState() => _ConfirmacaoTelaState();
}

class _ConfirmacaoTelaState extends State<ConfirmacaoTela> {
  late final _email = TextEditingController(text: widget.email);
  final _codigo = TextEditingController();
  final _form = GlobalKey<FormState>();
  bool _ocupado = false;
  String? _erro;
  String? _aviso;

  Future<void> _enviar({required bool reenviar}) async {
    if (_ocupado || !_form.currentState!.validate()) return;
    if (!reenviar && _codigo.text.length != 6) {
      setState(() => _erro = 'Digite os seis dígitos do código.');
      return;
    }
    final email = _email.text.trim();
    setState(() {
      _ocupado = true;
      _erro = null;
      _aviso = null;
    });
    try {
      if (reenviar) {
        await widget.api.solicitarCodigo(email);
        if (mounted)
          setState(
            () => _aviso =
                'Se a conta puder ser confirmada, o código será enviado.',
          );
      } else {
        await widget.api.confirmarEmail(email, _codigo.text);
        if (mounted) Navigator.pop(context, email);
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  void dispose() {
    _email.dispose();
    _codigo.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => EntradaFrame(
    titulo: 'Confirme seu e-mail',
    voltar: true,
    child: Form(
      key: _form,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          TextFormField(
            controller: _email,
            enabled: !_ocupado,
            validator: _validarEmail,
            keyboardType: TextInputType.emailAddress,
            decoration: const InputDecoration(labelText: 'E-mail'),
          ),
          const SizedBox(height: 12),
          TextFormField(
            controller: _codigo,
            enabled: !_ocupado,
            keyboardType: TextInputType.number,
            inputFormatters: [FilteringTextInputFormatter.digitsOnly],
            maxLength: 6,
            autofillHints: const [AutofillHints.oneTimeCode],
            decoration: const InputDecoration(
              labelText: 'Código de seis dígitos',
            ),
          ),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
          if (_aviso != null) ...[Aviso(_aviso!), const SizedBox(height: 12)],
          AcaoPrincipal(
            'Confirmar e-mail',
            acao: () => _enviar(reenviar: false),
            ocupado: _ocupado,
          ),
          TextButton(
            onPressed: _ocupado ? null : () => _enviar(reenviar: true),
            child: const Text('Enviar novo código'),
          ),
        ],
      ),
    ),
  );
}

class RecuperacaoTela extends StatefulWidget {
  const RecuperacaoTela({super.key, required this.api, this.email = ''});
  final ParallelMeApi api;
  final String email;

  @override
  State<RecuperacaoTela> createState() => _RecuperacaoTelaState();
}

class _RecuperacaoTelaState extends State<RecuperacaoTela> {
  late final _email = TextEditingController(text: widget.email);
  final _token = TextEditingController();
  final _senha = TextEditingController();
  final _form = GlobalKey<FormState>();
  bool _oc = false;
  bool _redefinindo = false;
  String? _erro;
  String? _aviso;

  Future<void> _enviar() async {
    if (_oc || !_form.currentState!.validate()) return;
    setState(() {
      _oc = true;
      _erro = null;
    });
    try {
      if (_redefinindo) {
        await widget.api.redefinirSenha(_token.text.trim(), _senha.text);
        if (mounted) Navigator.maybePop(context);
      } else {
        await widget.api.recuperarSenha(_email.text.trim());
        if (mounted)
          setState(() {
            _redefinindo = true;
            _aviso =
                'Se a conta puder ser recuperada, o e-mail terá o código de redefinição.';
          });
      }
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _oc = false);
    }
  }

  @override
  void dispose() {
    _email.dispose();
    _token.dispose();
    _senha.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => EntradaFrame(
    titulo: _redefinindo ? 'Redefina sua senha' : 'Recupere sua conta',
    voltar: true,
    child: Form(
      key: _form,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          if (_aviso != null) ...[Aviso(_aviso!), const SizedBox(height: 12)],
          if (_redefinindo) ...[
            TextFormField(
              controller: _token,
              enabled: !_oc,
              maxLength: 64,
              validator: (text) =>
                  RegExp(r'^[A-Fa-f0-9]{64}$').hasMatch(text?.trim() ?? '')
                  ? null
                  : 'Cole o código de recuperação recebido por e-mail.',
              decoration: const InputDecoration(
                labelText: 'Código de recuperação',
                counterText: '',
              ),
            ),
            const SizedBox(height: 12),
            TextFormField(
              controller: _senha,
              enabled: !_oc,
              validator: obrigatorio,
              obscureText: true,
              decoration: const InputDecoration(labelText: 'Nova senha'),
            ),
          ] else
            TextFormField(
              controller: _email,
              enabled: !_oc,
              validator: _validarEmail,
              keyboardType: TextInputType.emailAddress,
              decoration: const InputDecoration(labelText: 'E-mail'),
            ),
          if (_erro != null) ...[
            const SizedBox(height: 12),
            Aviso(_erro!, erro: true),
          ],
          const SizedBox(height: 16),
          AcaoPrincipal(
            _redefinindo ? 'Redefinir senha' : 'Solicitar recuperação',
            acao: _enviar,
            ocupado: _oc,
          ),
          if (!_redefinindo)
            TextButton(
              onPressed: _oc ? null : () => setState(() => _redefinindo = true),
              child: const Text('Já tenho um código'),
            ),
        ],
      ),
    ),
  );
}
