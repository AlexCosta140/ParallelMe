import AVKit
import Flutter
import PDFKit
import Speech
import UIKit

@main
@objc class AppDelegate: FlutterAppDelegate, FlutterImplicitEngineDelegate {
  private var reproducao: FlutterMethodChannel?
  private var canalTravessia: FlutterMethodChannel?
  private let vozTravessia = VozTravessia()

  override func application(
    _ application: UIApplication,
    didFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]?
  ) -> Bool {
    return super.application(application, didFinishLaunchingWithOptions: launchOptions)
  }

  func didInitializeImplicitFlutterEngine(_ engineBridge: FlutterImplicitEngineBridge) {
    GeneratedPluginRegistrant.register(with: engineBridge.pluginRegistry)
    let canal = FlutterMethodChannel(
      name: "parallelme/reproducao",
      binaryMessenger: engineBridge.applicationRegistrar.messenger()
    )
    canal.setMethodCallHandler { [weak self] call, result in
      guard call.method == "abrir" else {
        result(FlutterMethodNotImplemented)
        return
      }
      guard let self else {
        result(FlutterError(code: "MIDIA_INDISPONIVEL", message: nil, details: nil))
        return
      }
      self.reproduzir(call, result: result)
    }
    reproducao = canal
    let travessia = FlutterMethodChannel(
      name: "parallelme/travessia",
      binaryMessenger: engineBridge.applicationRegistrar.messenger()
    )
    travessia.setMethodCallHandler { [weak self] call, result in
      guard let self else { result(nil); return }
      self.vozTravessia.tratar(call, result)
    }
    canalTravessia = travessia
  }

  private func reproduzir(_ call: FlutterMethodCall, result: @escaping FlutterResult) {
    let extensoes = ["audio/wav": "wav", "audio/mpeg": "mp3", "audio/mp4": "m4a", "video/mp4": "mp4", "application/pdf": "pdf"]
    guard let dados = call.arguments as? [String: Any],
      let formato = dados["formato"] as? String,
      let extensao = extensoes[formato],
      let bytes = (dados["bytes"] as? FlutterStandardTypedData)?.data,
      !bytes.isEmpty, bytes.count <= 10_485_760
    else {
      result(FlutterError(code: "MIDIA_INVALIDA", message: nil, details: nil))
      return
    }

    let nome = dados["nome"] as? String
    DispatchQueue.global(qos: .userInitiated).async {
      let arquivos = FileManager.default
      let diretorio = arquivos.temporaryDirectory.appendingPathComponent("previas-midias", isDirectory: true)
      let destino = diretorio.appendingPathComponent(UUID().uuidString).appendingPathExtension(extensao)
      do {
        try arquivos.createDirectory(at: diretorio, withIntermediateDirectories: true)
        if let anteriores = try? arquivos.contentsOfDirectory(
          at: diretorio,
          includingPropertiesForKeys: [.contentModificationDateKey]
        ) {
          for arquivo in anteriores {
            if let atributos = try? arquivo.resourceValues(forKeys: [.contentModificationDateKey]),
              let modificado = atributos.contentModificationDate,
              Date().timeIntervalSince(modificado) > 86_400
            {
              try? arquivos.removeItem(at: arquivo)
            }
          }
        }
        try bytes.write(to: destino, options: [.atomic, .completeFileProtection])
      } catch {
        DispatchQueue.main.async {
          result(FlutterError(code: "MIDIA_INDISPONIVEL", message: nil, details: nil))
        }
        return
      }

      DispatchQueue.main.async {
        let janela = UIApplication.shared.connectedScenes
          .compactMap { $0 as? UIWindowScene }
          .filter { $0.activationState == .foregroundActive }
          .flatMap { $0.windows }.first(where: { $0.isKeyWindow })
        guard let controlador = janela?.rootViewController,
          controlador.presentedViewController == nil
        else {
          try? FileManager.default.removeItem(at: destino)
          result(FlutterError(code: "MIDIA_INDISPONIVEL", message: nil, details: nil))
          return
        }
        let previa: UIViewController
        if formato == "application/pdf" {
          previa = DocumentoController(arquivo: destino, nome: nome)
        } else {
          previa = ReproducaoController(arquivo: destino, nome: nome)
        }
        let navegacao = UINavigationController(rootViewController: previa)
        navegacao.modalPresentationStyle = .fullScreen
        controlador.present(navegacao, animated: true)
        result(nil)
      }
    }
  }
}

private final class ReproducaoController: UIViewController {
  private let arquivo: URL
  private let player = AVPlayerViewController()

  init(arquivo: URL, nome: String?) {
    self.arquivo = arquivo
    super.init(nibName: nil, bundle: nil)
    title = nome
  }

  required init?(coder: NSCoder) { return nil }

  override func viewDidLoad() {
    super.viewDidLoad()
    view.backgroundColor = .black
    navigationItem.leftBarButtonItem = UIBarButtonItem(
      title: "Voltar", style: .plain, target: self, action: #selector(fechar)
    )
    player.player = AVPlayer(url: arquivo)
    player.allowsPictureInPicturePlayback = false
    addChild(player)
    player.view.translatesAutoresizingMaskIntoConstraints = false
    view.addSubview(player.view)
    NSLayoutConstraint.activate([
      player.view.topAnchor.constraint(equalTo: view.safeAreaLayoutGuide.topAnchor),
      player.view.bottomAnchor.constraint(equalTo: view.safeAreaLayoutGuide.bottomAnchor),
      player.view.leadingAnchor.constraint(equalTo: view.leadingAnchor),
      player.view.trailingAnchor.constraint(equalTo: view.trailingAnchor),
    ])
    player.didMove(toParent: self)
    player.player?.play()
  }

  @objc private func fechar() {
    player.player?.pause()
    dismiss(animated: true)
  }

  deinit {
    player.player?.replaceCurrentItem(with: nil)
    try? FileManager.default.removeItem(at: arquivo)
  }
}

private final class DocumentoController: UIViewController {
  private let arquivo: URL

  init(arquivo: URL, nome: String?) {
    self.arquivo = arquivo
    super.init(nibName: nil, bundle: nil)
    title = nome
  }

  required init?(coder: NSCoder) { return nil }

  override func viewDidLoad() {
    super.viewDidLoad()
    view.backgroundColor = .systemBackground
    navigationItem.leftBarButtonItem = UIBarButtonItem(
      title: "Voltar", style: .plain, target: self, action: #selector(fechar)
    )
    guard let documento = PDFDocument(url: arquivo), !documento.isLocked, documento.pageCount > 0 else {
      let aviso = UILabel()
      aviso.text = "Não foi possível abrir este PDF."
      aviso.textAlignment = .center
      aviso.numberOfLines = 0
      montar(aviso)
      return
    }

    let leitor = PDFView()
    leitor.document = documento
    leitor.autoScales = true
    leitor.displayMode = .singlePageContinuous
    montar(leitor)
  }

  private func montar(_ conteudo: UIView) {
    conteudo.translatesAutoresizingMaskIntoConstraints = false
    view.addSubview(conteudo)
    NSLayoutConstraint.activate([
      conteudo.topAnchor.constraint(equalTo: view.safeAreaLayoutGuide.topAnchor),
      conteudo.bottomAnchor.constraint(equalTo: view.safeAreaLayoutGuide.bottomAnchor),
      conteudo.leadingAnchor.constraint(equalTo: view.safeAreaLayoutGuide.leadingAnchor),
      conteudo.trailingAnchor.constraint(equalTo: view.safeAreaLayoutGuide.trailingAnchor),
    ])
  }

  @objc private func fechar() {
    dismiss(animated: true)
  }

  deinit {
    try? FileManager.default.removeItem(at: arquivo)
  }
}


private final class VozTravessia {
  private let motor = AVAudioEngine()
  private let leitor = AVSpeechSynthesizer()
  private let reconhecimento = SFSpeechRecognizer(locale: Locale(identifier: "pt-BR"))
  private var tarefa: SFSpeechRecognitionTask?
  private var resposta: FlutterResult?
  private var sessao: UUID?
  private var tap = false
  private var limite: DispatchWorkItem?
  private var audioAnterior: (AVAudioSession.Category, AVAudioSession.Mode, AVAudioSession.CategoryOptions)?

  func tratar(_ call: FlutterMethodCall, _ result: @escaping FlutterResult) {
    switch call.method {
    case "ditar":
      ditar(result)
    case "ouvir":
      guard resposta == nil, let texto = call.arguments as? String, !texto.isEmpty,
        let voz = AVSpeechSynthesisVoice(language: "pt-BR")
      else { result(false); return }
      leitor.stopSpeaking(at: .immediate)
      let fala = AVSpeechUtterance(string: String(texto.prefix(2000)))
      fala.voice = voz
      leitor.speak(fala)
      result(true)
    case "fechar":
      terminar(nil)
      leitor.stopSpeaking(at: .immediate)
      result(nil)
    default:
      result(FlutterMethodNotImplemented)
    }
  }

  private func ditar(_ result: @escaping FlutterResult) {
    guard resposta == nil, reconhecimento?.supportsOnDeviceRecognition == true else {
      result(nil)
      return
    }
    leitor.stopSpeaking(at: .immediate)
    let id = UUID()
    sessao = id
    resposta = result
    SFSpeechRecognizer.requestAuthorization { [weak self] estado in
      DispatchQueue.main.async {
        guard let self, self.sessao == id else { return }
        guard estado == .authorized else { self.terminar(nil); return }
        AVAudioSession.sharedInstance().requestRecordPermission { [weak self] permitido in
          DispatchQueue.main.async {
            guard let self, self.sessao == id else { return }
            if permitido { self.iniciar(id) } else { self.terminar(nil) }
          }
        }
      }
    }
  }

  private func iniciar(_ id: UUID) {
    guard UIApplication.shared.applicationState == .active,
      let reconhecimento, reconhecimento.isAvailable,
      reconhecimento.supportsOnDeviceRecognition
    else { terminar(nil); return }
    let pedido = SFSpeechAudioBufferRecognitionRequest()
    pedido.requiresOnDeviceRecognition = true
    pedido.shouldReportPartialResults = true
    let audio = AVAudioSession.sharedInstance()
    audioAnterior = (audio.category, audio.mode, audio.categoryOptions)
    do {
      try audio.setCategory(.record, mode: .measurement, options: [])
      try audio.setActive(true)
      let entrada = motor.inputNode
      let formato = entrada.outputFormat(forBus: 0)
      guard formato.sampleRate > 0, formato.channelCount > 0 else {
        terminar(nil)
        return
      }
      entrada.installTap(onBus: 0, bufferSize: 1024, format: formato) { buffer, _ in
        pedido.append(buffer)
      }
      tap = true
      tarefa = reconhecimento.recognitionTask(with: pedido) { [weak self] resultado, erro in
        DispatchQueue.main.async {
          guard let self, self.sessao == id else { return }
          if let resultado, resultado.isFinal {
            self.terminar(resultado.bestTranscription.formattedString)
          } else if erro != nil {
            self.terminar(nil)
          }
        }
      }
      motor.prepare()
      try motor.start()
      let fecharAudio = DispatchWorkItem { [weak self] in
        guard let self, self.sessao == id else { return }
        self.motor.stop()
        if self.tap {
          self.motor.inputNode.removeTap(onBus: 0)
          self.tap = false
        }
        pedido.endAudio()
        let encerrar = DispatchWorkItem { [weak self] in
          guard let self, self.sessao == id else { return }
          self.terminar(nil)
        }
        self.limite = encerrar
        DispatchQueue.main.asyncAfter(deadline: .now() + 3, execute: encerrar)
      }
      limite = fecharAudio
      DispatchQueue.main.asyncAfter(deadline: .now() + 10, execute: fecharAudio)
    } catch {
      terminar(nil)
    }
  }

  private func terminar(_ texto: String?) {
    let retorno = resposta
    resposta = nil
    sessao = nil
    limite?.cancel()
    limite = nil
    if motor.isRunning { motor.stop() }
    if tap {
      motor.inputNode.removeTap(onBus: 0)
      tap = false
    }
    tarefa?.cancel()
    tarefa = nil
    if let anterior = audioAnterior {
      audioAnterior = nil
      let audio = AVAudioSession.sharedInstance()
      try? audio.setActive(false, options: .notifyOthersOnDeactivation)
      try? audio.setCategory(anterior.0, mode: anterior.1, options: anterior.2)
    }
    retorno?(texto.map { String($0.prefix(260)) })
  }
}
