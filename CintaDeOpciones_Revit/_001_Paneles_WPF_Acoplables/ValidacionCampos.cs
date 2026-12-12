using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables
{
    /// <summary>Qué acepta un campo de texto.</summary>
    public enum ReglaCampo
    {
        /// <summary>Sin validación.</summary>
        Ninguna,
        /// <summary>Un número cualquiera (coma o punto decimal). Vacío se acepta.</summary>
        NumeroOpcional,
        /// <summary>Un número cualquiera; vacío no se acepta.</summary>
        Numero,
        /// <summary>Un número mayor que cero.</summary>
        Positivo,
        /// <summary>Lista de 1 a 100 números positivos separados por ; , espacio o salto de línea.</summary>
        ListaPositivos
    }

    /// <summary>
    /// Validación visual de los campos de texto de todos los WPF.
    /// En XAML: v:ValidacionCampos.Regla="Positivo" (xmlns:v apuntando a este namespace).
    /// Mientras el valor es incorrecto el campo se pinta de rojo (estilo en EstilosAddin.xaml)
    /// y muestra el motivo al pasar el mouse. Al salir del campo, o al usar Avisar desde
    /// el código, aparece un aviso flotante semitransparente debajo del campo que se va solo.
    /// </summary>
    public static class ValidacionCampos
    {
        private static readonly TimeSpan DuracionAviso = TimeSpan.FromSeconds(3.5);

        public static readonly DependencyProperty ReglaProperty = DependencyProperty.RegisterAttached(
            "Regla", typeof(ReglaCampo), typeof(ValidacionCampos),
            new PropertyMetadata(ReglaCampo.Ninguna, AlCambiarRegla));

        public static readonly DependencyProperty EsInvalidoProperty = DependencyProperty.RegisterAttached(
            "EsInvalido", typeof(bool), typeof(ValidacionCampos), new PropertyMetadata(false));

        public static readonly DependencyProperty MensajeProperty = DependencyProperty.RegisterAttached(
            "Mensaje", typeof(string), typeof(ValidacionCampos), new PropertyMetadata(null));

        private static readonly DependencyProperty AvisoProperty = DependencyProperty.RegisterAttached(
            "Aviso", typeof(Popup), typeof(ValidacionCampos), new PropertyMetadata(null));

        public static ReglaCampo GetRegla(DependencyObject d) { return (ReglaCampo)d.GetValue(ReglaProperty); }
        public static void SetRegla(DependencyObject d, ReglaCampo valor) { d.SetValue(ReglaProperty, valor); }
        public static bool GetEsInvalido(DependencyObject d) { return (bool)d.GetValue(EsInvalidoProperty); }
        public static void SetEsInvalido(DependencyObject d, bool valor) { d.SetValue(EsInvalidoProperty, valor); }
        public static string GetMensaje(DependencyObject d) { return (string)d.GetValue(MensajeProperty); }
        public static void SetMensaje(DependencyObject d, string valor) { d.SetValue(MensajeProperty, valor); }

        private static void AlCambiarRegla(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            TextBox campo = d as TextBox;
            if (campo == null)
                return;

            campo.TextChanged -= AlCambiarTexto;
            campo.LostKeyboardFocus -= AlSalirDelCampo;
            if ((ReglaCampo)e.NewValue != ReglaCampo.Ninguna)
            {
                campo.TextChanged += AlCambiarTexto;
                campo.LostKeyboardFocus += AlSalirDelCampo;
            }
            Validar(campo);
        }

        private static void AlCambiarTexto(object sender, TextChangedEventArgs e)
        {
            TextBox campo = (TextBox)sender;
            if (Validar(campo))
                CerrarAviso(campo);
        }

        private static void AlSalirDelCampo(object sender, RoutedEventArgs e)
        {
            TextBox campo = (TextBox)sender;
            if (!Validar(campo))
                MostrarAviso(campo, GetMensaje(campo));
        }

        /// <summary>Revisa el campo, actualiza su color y devuelve si el valor es válido.</summary>
        public static bool Validar(TextBox campo)
        {
            if (campo == null)
                return true;

            string mensaje = MotivoInvalido(GetRegla(campo), campo.Text);
            SetEsInvalido(campo, mensaje != null);
            SetMensaje(campo, mensaje);
            return mensaje == null;
        }

        /// <summary>
        /// Para los botones: si el campo es incorrecto, lo marca, muestra el aviso flotante,
        /// le da el foco y devuelve false. Si es correcto devuelve true.
        /// </summary>
        public static bool Comprobar(TextBox campo)
        {
            if (Validar(campo))
                return true;
            Avisar(campo, GetMensaje(campo));
            return false;
        }

        /// <summary>Marca el campo como incorrecto y muestra el aviso flotante con este texto.</summary>
        public static void Avisar(TextBox campo, string mensaje)
        {
            if (campo == null)
                return;
            SetEsInvalido(campo, true);
            SetMensaje(campo, mensaje);
            MostrarAviso(campo, mensaje);
            campo.Focus();
            campo.SelectAll();
        }

        /// <summary>Devuelve null si el texto cumple la regla, o el motivo si no.</summary>
        public static string MotivoInvalido(ReglaCampo regla, string texto)
        {
            texto = (texto ?? "").Trim();
            double numero;
            switch (regla)
            {
                case ReglaCampo.NumeroOpcional:
                    if (texto.Length == 0 || TryLeerNumero(texto, out numero))
                        return null;
                    return "Escribí un número (podés usar coma o punto decimal) o dejalo vacío.";

                case ReglaCampo.Numero:
                    if (TryLeerNumero(texto, out numero))
                        return null;
                    return "Escribí un número (podés usar coma o punto decimal).";

                case ReglaCampo.Positivo:
                    if (TryLeerNumero(texto, out numero) && numero > 0)
                        return null;
                    return "Escribí un número mayor que cero.";

                case ReglaCampo.ListaPositivos:
                    IList<double> valores;
                    if (TryLeerLista(texto, out valores))
                        return null;
                    return "Escribí entre 1 y 100 números mayores que cero, separados por punto y coma (el decimal, con punto).";

                default:
                    return null;
            }
        }

        /// <summary>Lee un número con coma o punto decimal.</summary>
        public static bool TryLeerNumero(string texto, out double valor)
        {
            valor = 0;
            if (String.IsNullOrWhiteSpace(texto))
                return false;
            return Double.TryParse(texto.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor)
                && !Double.IsNaN(valor) && !Double.IsInfinity(valor);
        }

        /// <summary>
        /// Lee una lista de números positivos. Separadores: coma, punto y coma, espacio,
        /// tabulación y salto de línea (dentro de una lista el decimal va con punto).
        /// </summary>
        public static bool TryLeerLista(string texto, out IList<double> valores)
        {
            valores = new List<double>();
            if (String.IsNullOrWhiteSpace(texto))
                return false;

            string[] partes = texto.Split(new[] { ',', ';', '\r', '\n', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length < 1 || partes.Length > 100)
                return false;

            foreach (string parte in partes)
            {
                double valor;
                if (!TryLeerNumero(parte, out valor) || valor <= 0)
                    return false;
                valores.Add(valor);
            }
            return true;
        }

        // ----- Aviso flotante -----

        private static void MostrarAviso(TextBox campo, string mensaje)
        {
            if (String.IsNullOrEmpty(mensaje) || !campo.IsVisible)
                return;

            CerrarAviso(campo);

            TextBlock texto = new TextBlock
            {
                Text = mensaje,
                Foreground = Brushes.White,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = Math.Max(180, campo.ActualWidth)
            };
            Border fondo = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0xE0, 0xB4, 0x23, 0x18)),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 3, 0, 0),
                Child = texto
            };
            Popup aviso = new Popup
            {
                PlacementTarget = campo,
                Placement = PlacementMode.Bottom,
                AllowsTransparency = true,
                StaysOpen = true,
                IsHitTestVisible = false,
                Focusable = false,
                PopupAnimation = PopupAnimation.Fade,
                Child = fondo
            };
            campo.SetValue(AvisoProperty, aviso);
            aviso.IsOpen = true;

            DispatcherTimer temporizador = new DispatcherTimer { Interval = DuracionAviso };
            temporizador.Tick += (s, e) =>
            {
                temporizador.Stop();
                if (campo.GetValue(AvisoProperty) == aviso)
                    CerrarAviso(campo);
            };
            temporizador.Start();
        }

        private static void CerrarAviso(TextBox campo)
        {
            Popup aviso = campo.GetValue(AvisoProperty) as Popup;
            if (aviso == null)
                return;
            aviso.IsOpen = false;
            campo.ClearValue(AvisoProperty);
        }
    }
}
