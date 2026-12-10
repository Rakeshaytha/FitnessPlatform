namespace FitnessPlatform.Contracts.Profiles;

public sealed record MemberLanguage(string Code, string Name, string Exercises, string Plans, string History,
    string Milestones, string Settings, string Language, string Terms, string Privacy, string Subscriptions)
{
    public string PreviewLabel => Code switch
    {
        "ar" => "معاينة اللغة",
        "hi" => "भाषा पूर्वावलोकन",
        "te" => "భాష ప్రివ్యూ",
        "kn" => "ಭಾಷೆಯ ಪೂರ್ವವೀಕ್ಷಣೆ",
        "ta" => "மொழி முன்னோட்டம்",
        "ml" => "ഭാഷാ പ്രിവ്യൂ",
        "bn" => "ভাষার প্রিভিউ",
        "mr" => "भाषेचे पूर्वावलोकन",
        "es" => "Vista previa del idioma",
        "it" => "Anteprima della lingua",
        "de" => "Sprachvorschau",
        "fr" => "Aperçu de la langue",
        _ => "Language Preview"
    };

    public bool RightToLeft => Code == "ar";
    public bool Indian => Code is "hi" or "te" or "kn" or "ta" or "ml" or "bn" or "mr";

    public static IReadOnlyList<MemberLanguage> Options { get; } =
    [
        new("en", "English", "Exercises", "Plans", "History", "Milestones", "Settings", "Language", "Terms and conditions", "Privacy policy", "Subscription information"),
        new("ar", "العربية", "التمارين", "الخطط", "السجل", "الإنجازات", "الإعدادات", "اللغة", "الشروط والأحكام", "سياسة الخصوصية", "معلومات الاشتراك"),
        new("hi", "हिन्दी", "व्यायाम", "योजनाएँ", "इतिहास", "उपलब्धियाँ", "सेटिंग्स", "भाषा", "नियम और शर्तें", "गोपनीयता नीति", "सदस्यता की जानकारी"),
        new("te", "తెలుగు", "వ్యాయామాలు", "ప్రణాళికలు", "చరిత్ర", "మైలురాళ్లు", "సెట్టింగ్‌లు", "భాష", "నిబంధనలు", "గోప్యతా విధానం", "సభ్యత్వ సమాచారం"),
        new("kn", "ಕನ್ನಡ", "ವ್ಯಾಯಾಮಗಳು", "ಯೋಜನೆಗಳು", "ಇತಿಹಾಸ", "ಸಾಧನೆಗಳು", "ಸೆಟ್ಟಿಂಗ್‌ಗಳು", "ಭಾಷೆ", "ನಿಯಮಗಳು ಮತ್ತು ಷರತ್ತುಗಳು", "ಗೌಪ್ಯತಾ ನೀತಿ", "ಚಂದಾದಾರಿಕೆ ಮಾಹಿತಿ"),
        new("ta", "தமிழ்", "பயிற்சிகள்", "திட்டங்கள்", "வரலாறு", "சாதனைகள்", "அமைப்புகள்", "மொழி", "விதிமுறைகள்", "தனியுரிமைக் கொள்கை", "சந்தா விவரங்கள்"),
        new("ml", "മലയാളം", "വ്യായാമങ്ങൾ", "പദ്ധതികൾ", "ചരിത്രം", "നേട്ടങ്ങൾ", "ക്രമീകരണങ്ങൾ", "ഭാഷ", "നിബന്ധനകൾ", "സ്വകാര്യതാ നയം", "സബ്‌സ്‌ക്രിപ്‌ഷൻ വിവരങ്ങൾ"),
        new("bn", "বাংলা", "ব্যায়াম", "পরিকল্পনা", "ইতিহাস", "মাইলফলক", "সেটিংস", "ভাষা", "শর্তাবলি", "গোপনীয়তা নীতি", "সাবস্ক্রিপশনের তথ্য"),
        new("mr", "मराठी", "व्यायाम", "योजना", "इतिहास", "टप्पे", "सेटिंग्ज", "भाषा", "अटी व शर्ती", "गोपनीयता धोरण", "सदस्यत्वाची माहिती"),
        new("es", "Español", "Ejercicios", "Planes", "Historial", "Logros", "Ajustes", "Idioma", "Términos y condiciones", "Política de privacidad", "Información de suscripción"),
        new("it", "Italiano", "Esercizi", "Piani", "Cronologia", "Traguardi", "Impostazioni", "Lingua", "Termini e condizioni", "Informativa sulla privacy", "Informazioni sull’abbonamento"),
        new("de", "Deutsch", "Übungen", "Pläne", "Verlauf", "Meilensteine", "Einstellungen", "Sprache", "Allgemeine Geschäftsbedingungen", "Datenschutzerklärung", "Abonnementinformationen"),
        new("fr", "Français", "Exercices", "Programmes", "Historique", "Objectifs", "Paramètres", "Langue", "Conditions générales", "Politique de confidentialité", "Informations sur l’abonnement")
    ];

    public static MemberLanguage Find(string? code) =>
        Options.FirstOrDefault(language => string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase)) ?? Options[0];
}
