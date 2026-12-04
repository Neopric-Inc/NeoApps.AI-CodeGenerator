using System;
using System.Collections.Generic;

namespace nkv.MicroService.API.Voice
{
    /// <summary>
    /// The interviewer's fixed lines in the interview's language (English, French, Spanish, Portuguese, German; others use
    /// English). Replies about the person's answers come from the AI, which is told to use the interview's language.
    /// </summary>
    public sealed class Phrases
    {
        public string Intro, WelcomeBack, Continue, SkippedRequired, SkippedOptional, SkipFine, FinishSkipped, Closing, ClosingMissing,
            ClosingCheck, AfterDone, NotProcessed, NotCaught, Trouble, TroubleShort, Paused, Stopped, Handoff, Sure, SureWhich, More,
            IsIt, Or, ForExample, PickOnScreen, PickSeveral, Scale, WantRight,
            YesNo, PickOne, PickAtLeastOne, GiveNumber, Between, GiveDate;
        public string[] Acks;

        static readonly Dictionary<string, Phrases> All = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = new()
            {
                YesNo = "Answer yes or no.", PickOne = "Pick one of: {0}.", PickAtLeastOne = "Pick at least one option.", GiveNumber = "Give a number.", Between = "The number must be between {0} and {1}.", GiveDate = "Give a date, like 2024-03-15.",
                Intro = "Hi, I'm an AI assistant, and I'll take you through {0}. You can answer by talking, tapping the options on screen, or typing. Your answers are saved as we go, and you can change any of them before you submit.",
                WelcomeBack = "Welcome back. Let's carry on where we left off.", Continue = "Great, let's continue.",
                SkippedRequired = "That's fine, we can come back to it.", SkippedOptional = "No problem.", SkipFine = "That's fine.",
                FinishSkipped = "Before we finish, one question that's needed was skipped.", Closing = "That's all my questions, thank you.",
                ClosingMissing = " A few required answers are still open; they're marked on the screen.", ClosingCheck = " Please check your answers on the screen, then press Submit.",
                AfterDone = "You can change any answer on the screen, then press Submit when you're ready.",
                NotProcessed = "Sorry, I couldn't process that. Could you say it again, or tap your answer on the screen?",
                NotCaught = "Sorry, I didn't catch that.", WantRight = "Sorry, I want to get this right.",
                Trouble = "I'm having trouble understanding. You can tap your answer on the screen, or type it below.",
                TroubleShort = "Having trouble hearing you? Tap an option or type your answer below.",
                Paused = "Of course, take your time. Say 'continue' when you're ready.",
                Stopped = "Okay, we'll stop here. Your answers so far are saved, and you can come back to finish.",
                Handoff = "Thank you for telling me. Someone from the team will follow up with you.", Sure = "Sure.",
                SureWhich = "Sure. Tap the answer you'd like to change on the screen, or tell me which question.", More = "Could you tell me a bit more?",
                IsIt = "Is it", Or = "or", ForExample = "For example:", PickOnScreen = "You can pick from the options on the screen.",
                PickSeveral = "You can name several, or pick them on the screen.", Scale = "On a scale from {0} to {1}.",
                Acks = new[] { "Got it.", "Thank you.", "Okay.", "Thanks.", "Noted." },
            },
            ["fr"] = new()
            {
                YesNo = "Répondez oui ou non.", PickOne = "Choisissez parmi : {0}.", PickAtLeastOne = "Choisissez au moins une option.", GiveNumber = "Donnez un nombre.", Between = "Le nombre doit être entre {0} et {1}.", GiveDate = "Donnez une date, par exemple le 15 mars 2024.",
                Intro = "Bonjour, je suis un assistant IA et je vais vous guider dans {0}. Vous pouvez répondre en parlant, en touchant les options à l'écran ou en écrivant. Vos réponses sont enregistrées au fur et à mesure, et vous pourrez les modifier avant de les envoyer.",
                WelcomeBack = "Bon retour. Reprenons là où nous nous étions arrêtés.", Continue = "Très bien, continuons.",
                SkippedRequired = "D'accord, nous y reviendrons.", SkippedOptional = "Pas de problème.", SkipFine = "D'accord.",
                FinishSkipped = "Avant de terminer, une question nécessaire a été passée.", Closing = "C'est tout pour mes questions, merci.",
                ClosingMissing = " Quelques réponses obligatoires manquent encore ; elles sont indiquées à l'écran.", ClosingCheck = " Vérifiez vos réponses à l'écran, puis appuyez sur Envoyer.",
                AfterDone = "Vous pouvez modifier n'importe quelle réponse à l'écran, puis appuyer sur Envoyer quand vous êtes prêt.",
                NotProcessed = "Désolé, je n'ai pas pu traiter cela. Pouvez-vous répéter, ou toucher votre réponse à l'écran ?",
                NotCaught = "Désolé, je n'ai pas bien compris.", WantRight = "Désolé, je veux être sûr de bien noter.",
                Trouble = "J'ai du mal à comprendre. Vous pouvez toucher votre réponse à l'écran, ou l'écrire ci-dessous.",
                TroubleShort = "Vous avez du mal à vous faire entendre ? Touchez une option ou écrivez votre réponse ci-dessous.",
                Paused = "Bien sûr, prenez votre temps. Dites « continuer » quand vous êtes prêt.",
                Stopped = "D'accord, on s'arrête ici. Vos réponses sont enregistrées et vous pourrez revenir terminer.",
                Handoff = "Merci de me l'avoir dit. Une personne de l'équipe vous recontactera.", Sure = "Bien sûr.",
                SureWhich = "Bien sûr. Touchez la réponse à modifier à l'écran, ou dites-moi laquelle.", More = "Pouvez-vous m'en dire un peu plus ?",
                IsIt = "Est-ce", Or = "ou", ForExample = "Par exemple :", PickOnScreen = "Vous pouvez choisir parmi les options à l'écran.",
                PickSeveral = "Vous pouvez en citer plusieurs, ou les choisir à l'écran.", Scale = "Sur une échelle de {0} à {1}.",
                Acks = new[] { "C'est noté.", "Merci.", "D'accord.", "Très bien.", "Entendu." },
            },
            ["es"] = new()
            {
                YesNo = "Responda sí o no.", PickOne = "Elija una de: {0}.", PickAtLeastOne = "Elija al menos una opción.", GiveNumber = "Diga un número.", Between = "El número debe estar entre {0} y {1}.", GiveDate = "Diga una fecha, por ejemplo el 15 de marzo de 2024.",
                Intro = "Hola, soy un asistente de IA y le guiaré en {0}. Puede responder hablando, tocando las opciones en la pantalla o escribiendo. Sus respuestas se guardan a medida que avanzamos y puede cambiarlas antes de enviarlas.",
                WelcomeBack = "Bienvenido de nuevo. Sigamos donde lo dejamos.", Continue = "Muy bien, continuemos.",
                SkippedRequired = "De acuerdo, volveremos a ella.", SkippedOptional = "No hay problema.", SkipFine = "De acuerdo.",
                FinishSkipped = "Antes de terminar, se omitió una pregunta necesaria.", Closing = "Esas son todas mis preguntas, gracias.",
                ClosingMissing = " Faltan algunas respuestas obligatorias; están marcadas en la pantalla.", ClosingCheck = " Revise sus respuestas en la pantalla y pulse Enviar.",
                AfterDone = "Puede cambiar cualquier respuesta en la pantalla y pulsar Enviar cuando esté listo.",
                NotProcessed = "Lo siento, no pude procesarlo. ¿Puede repetirlo o tocar su respuesta en la pantalla?",
                NotCaught = "Lo siento, no le entendí.", WantRight = "Lo siento, quiero anotarlo bien.",
                Trouble = "Me cuesta entenderle. Puede tocar su respuesta en la pantalla o escribirla abajo.",
                TroubleShort = "¿Le cuesta que le escuche? Toque una opción o escriba su respuesta abajo.",
                Paused = "Claro, tómese su tiempo. Diga «continuar» cuando esté listo.",
                Stopped = "De acuerdo, paramos aquí. Sus respuestas están guardadas y puede volver para terminar.",
                Handoff = "Gracias por decírmelo. Alguien del equipo se pondrá en contacto con usted.", Sure = "Claro.",
                SureWhich = "Claro. Toque en la pantalla la respuesta que quiere cambiar, o dígame cuál.", More = "¿Puede contarme un poco más?",
                IsIt = "¿Es", Or = "o", ForExample = "Por ejemplo:", PickOnScreen = "Puede elegir entre las opciones de la pantalla.",
                PickSeveral = "Puede nombrar varias o elegirlas en la pantalla.", Scale = "En una escala del {0} al {1}.",
                Acks = new[] { "Entendido.", "Gracias.", "De acuerdo.", "Muy bien.", "Anotado." },
            },
            ["pt"] = new()
            {
                YesNo = "Responda sim ou não.", PickOne = "Escolha uma de: {0}.", PickAtLeastOne = "Escolha pelo menos uma opção.", GiveNumber = "Diga um número.", Between = "O número deve estar entre {0} e {1}.", GiveDate = "Diga uma data, por exemplo 15 de março de 2024.",
                Intro = "Olá, sou um assistente de IA e vou guiá-lo em {0}. Pode responder falando, tocando nas opções da tela ou escrevendo. As respostas são guardadas à medida que avançamos e pode alterá-las antes de enviar.",
                WelcomeBack = "Bem-vindo de volta. Vamos continuar de onde paramos.", Continue = "Ótimo, vamos continuar.",
                SkippedRequired = "Tudo bem, voltamos a ela depois.", SkippedOptional = "Sem problema.", SkipFine = "Tudo bem.",
                FinishSkipped = "Antes de terminar, uma pergunta necessária ficou sem resposta.", Closing = "São todas as minhas perguntas, obrigado.",
                ClosingMissing = " Ainda faltam algumas respostas obrigatórias; estão marcadas na tela.", ClosingCheck = " Confira as respostas na tela e toque em Enviar.",
                AfterDone = "Pode alterar qualquer resposta na tela e tocar em Enviar quando estiver pronto.",
                NotProcessed = "Desculpe, não consegui processar. Pode repetir, ou tocar na resposta na tela?",
                NotCaught = "Desculpe, não entendi.", WantRight = "Desculpe, quero anotar corretamente.",
                Trouble = "Estou com dificuldade para entender. Pode tocar na resposta na tela ou escrevê-la abaixo.",
                TroubleShort = "Dificuldade para ser ouvido? Toque numa opção ou escreva a resposta abaixo.",
                Paused = "Claro, sem pressa. Diga «continuar» quando estiver pronto.",
                Stopped = "Certo, paramos aqui. As respostas estão guardadas e pode voltar para terminar.",
                Handoff = "Obrigado por me dizer. Alguém da equipe entrará em contato.", Sure = "Claro.",
                SureWhich = "Claro. Toque na resposta que quer mudar na tela, ou diga qual.", More = "Pode me contar um pouco mais?",
                IsIt = "É", Or = "ou", ForExample = "Por exemplo:", PickOnScreen = "Pode escolher entre as opções da tela.",
                PickSeveral = "Pode dizer várias, ou escolhê-las na tela.", Scale = "Numa escala de {0} a {1}.",
                Acks = new[] { "Anotado.", "Obrigado.", "Certo.", "Muito bem.", "Entendido." },
            },
            ["de"] = new()
            {
                YesNo = "Antworten Sie mit Ja oder Nein.", PickOne = "Wählen Sie eine Option: {0}.", PickAtLeastOne = "Wählen Sie mindestens eine Option.", GiveNumber = "Nennen Sie eine Zahl.", Between = "Die Zahl muss zwischen {0} und {1} liegen.", GiveDate = "Nennen Sie ein Datum, zum Beispiel den 15. März 2024.",
                Intro = "Hallo, ich bin ein KI-Assistent und führe Sie durch {0}. Sie können sprechen, die Optionen auf dem Bildschirm antippen oder tippen. Ihre Antworten werden laufend gespeichert, und Sie können sie vor dem Absenden ändern.",
                WelcomeBack = "Willkommen zurück. Machen wir dort weiter, wo wir aufgehört haben.", Continue = "Gut, machen wir weiter.",
                SkippedRequired = "In Ordnung, wir kommen darauf zurück.", SkippedOptional = "Kein Problem.", SkipFine = "In Ordnung.",
                FinishSkipped = "Bevor wir aufhören: Eine notwendige Frage wurde übersprungen.", Closing = "Das waren alle meine Fragen, vielen Dank.",
                ClosingMissing = " Einige Pflichtantworten fehlen noch; sie sind auf dem Bildschirm markiert.", ClosingCheck = " Bitte prüfen Sie Ihre Antworten auf dem Bildschirm und tippen Sie auf Senden.",
                AfterDone = "Sie können jede Antwort auf dem Bildschirm ändern und auf Senden tippen, wenn Sie bereit sind.",
                NotProcessed = "Entschuldigung, das konnte ich nicht verarbeiten. Können Sie es wiederholen oder die Antwort antippen?",
                NotCaught = "Entschuldigung, das habe ich nicht verstanden.", WantRight = "Entschuldigung, ich möchte es richtig notieren.",
                Trouble = "Ich verstehe Sie schlecht. Tippen Sie Ihre Antwort auf dem Bildschirm an oder schreiben Sie sie unten.",
                TroubleShort = "Schwer zu verstehen? Tippen Sie eine Option an oder schreiben Sie Ihre Antwort unten.",
                Paused = "Natürlich, lassen Sie sich Zeit. Sagen Sie „weiter“, wenn Sie bereit sind.",
                Stopped = "In Ordnung, wir hören hier auf. Ihre Antworten sind gespeichert, Sie können später weitermachen.",
                Handoff = "Danke, dass Sie es mir sagen. Jemand aus dem Team meldet sich bei Ihnen.", Sure = "Gern.",
                SureWhich = "Gern. Tippen Sie die Antwort an, die Sie ändern möchten, oder sagen Sie mir welche.", More = "Können Sie mir etwas mehr erzählen?",
                IsIt = "Ist es", Or = "oder", ForExample = "Zum Beispiel:", PickOnScreen = "Sie können aus den Optionen auf dem Bildschirm wählen.",
                PickSeveral = "Sie können mehrere nennen oder auf dem Bildschirm auswählen.", Scale = "Auf einer Skala von {0} bis {1}.",
                Acks = new[] { "Notiert.", "Danke.", "In Ordnung.", "Gut.", "Verstanden." },
            },
        };

        public static Phrases For(string language)
        {
            var key = (language ?? "en").Split('-', '_')[0];
            return All.TryGetValue(key, out var p) ? p : All["en"];
        }

        public string Ack(int turn) => Acks[turn % Acks.Length];
    }
}
