using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Markup;

namespace CalcIndep.Plugin
{
    // Plantillas de ComboBox, CheckBox, ListBox, DataGrid y TabControl con el aspecto común. Se leen como texto en tiempo de
    // ejecución (XamlReader.Parse), sin archivos .xaml compilados, para no depender de BAML dentro de Eclipse.
    internal static class Plantillas
    {
        static ResourceDictionary dic;

        public static ResourceDictionary Diccionario
        {
            get
            {
                if (dic == null) dic = (ResourceDictionary)XamlReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(Xaml)));
                return dic;
            }
        }

        const string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

  <SolidColorBrush x:Key='cAccion' Color='#0F766E'/>
  <SolidColorBrush x:Key='cAccionClaro' Color='#F2F9F9'/>
  <SolidColorBrush x:Key='cBorde' Color='#C5D2D3'/>
  <SolidColorBrush x:Key='cBordeSuave' Color='#DDE6E6'/>
  <SolidColorBrush x:Key='cPanel' Color='#F7FAFA'/>
  <SolidColorBrush x:Key='cSuave' Color='#5B6F72'/>
  <SolidColorBrush x:Key='cDeshab' Color='#8A9A9C'/>

  <!-- ComboBox (sin edición) -->
  <Style TargetType='ComboBoxItem'>
    <Setter Property='Padding' Value='10,6'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ComboBoxItem'>
          <Border x:Name='b' Background='Transparent' Padding='{TemplateBinding Padding}' CornerRadius='4' Margin='2,1'>
            <ContentPresenter/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='#E3EFEE'/></Trigger>
            <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='#CFE5E3'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='ComboBox'>
    <Setter Property='Background' Value='White'/>
    <Setter Property='BorderBrush' Value='{StaticResource cBorde}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Padding' Value='8,5'/>
    <Setter Property='MinHeight' Value='30'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ComboBox'>
          <Grid>
            <ToggleButton x:Name='tg' Focusable='False' ClickMode='Press'
                          IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
              <ToggleButton.Template>
                <ControlTemplate TargetType='ToggleButton'>
                  <Border x:Name='bd' CornerRadius='6' Background='{Binding Background, RelativeSource={RelativeSource AncestorType=ComboBox}}'
                          BorderBrush='{Binding BorderBrush, RelativeSource={RelativeSource AncestorType=ComboBox}}' BorderThickness='1'>
                    <Path Data='M0,0 L4,4 L8,0' Stroke='#5B6F72' StrokeThickness='1.6' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,10,0'/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bd' Property='BorderBrush' Value='#0F766E'/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible='False' Margin='{TemplateBinding Padding}' VerticalAlignment='Center' HorizontalAlignment='Left'
                              Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'/>
            <Popup IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False' PopupAnimation='None'>
              <Border MinWidth='{Binding ActualWidth, ElementName=tg}' MaxHeight='{TemplateBinding MaxDropDownHeight}' Background='White'
                      BorderBrush='{StaticResource cBorde}' BorderThickness='1' CornerRadius='6' Margin='0,2,8,8' Padding='0,3'>
                <Border.Effect><DropShadowEffect BlurRadius='8' ShadowDepth='2' Opacity='0.25'/></Border.Effect>
                <ScrollViewer><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter TargetName='tg' Property='Opacity' Value='0.55'/>
              <Setter Property='Foreground' Value='{StaticResource cDeshab}'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- CheckBox -->
  <Style TargetType='CheckBox'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='CheckBox'>
          <StackPanel Orientation='Horizontal' Background='Transparent'>
            <Border x:Name='cuadro' Width='17' Height='17' CornerRadius='4' BorderThickness='1' BorderBrush='#9FB2B3' Background='White' VerticalAlignment='Center'>
              <Path x:Name='tilde' Data='M3,8 L6.5,11.5 L13,4.5' Stroke='White' StrokeThickness='2' Visibility='Collapsed' Margin='0,0,0,0'/>
            </Border>
            <ContentPresenter Margin='7,0,0,0' VerticalAlignment='Center' RecognizesAccessKey='True'/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='cuadro' Property='Background' Value='#0F766E'/>
              <Setter TargetName='cuadro' Property='BorderBrush' Value='#0F766E'/>
              <Setter TargetName='tilde' Property='Visibility' Value='Visible'/>
            </Trigger>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='cuadro' Property='BorderBrush' Value='#0F766E'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ListBox -->
  <Style TargetType='ListBox'>
    <Setter Property='BorderBrush' Value='{StaticResource cBorde}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Background' Value='White'/>
    <Setter Property='Padding' Value='3'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ListBox'>
          <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='6'>
            <ScrollViewer Padding='{TemplateBinding Padding}' Focusable='False'><ItemsPresenter/></ScrollViewer>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='ListBoxItem'>
    <Setter Property='Padding' Value='8,5'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ListBoxItem'>
          <Border x:Name='b' Background='Transparent' BorderBrush='Transparent' BorderThickness='1' CornerRadius='5' Padding='{TemplateBinding Padding}' Margin='0,1'>
            <ContentPresenter/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#F2F6F6'/></Trigger>
            <Trigger Property='IsSelected' Value='True'>
              <Setter TargetName='b' Property='Background' Value='#F2F9F9'/>
              <Setter TargetName='b' Property='BorderBrush' Value='#0F766E'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- DataGrid -->
  <Style TargetType='DataGrid'>
    <Setter Property='Background' Value='White'/>
    <Setter Property='BorderBrush' Value='{StaticResource cBorde}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='GridLinesVisibility' Value='Horizontal'/>
    <Setter Property='HorizontalGridLinesBrush' Value='#EEF2F2'/>
    <Setter Property='RowHeaderWidth' Value='0'/>
    <Setter Property='RowBackground' Value='White'/>
    <Setter Property='AlternatingRowBackground' Value='#FAFCFC'/>
  </Style>
  <Style TargetType='DataGridColumnHeader'>
    <Setter Property='Background' Value='#F7FAFA'/>
    <Setter Property='Foreground' Value='#5B6F72'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Padding' Value='8,7'/>
    <Setter Property='BorderBrush' Value='#DDE6E6'/>
    <Setter Property='BorderThickness' Value='0,0,0,1'/>
  </Style>
  <Style TargetType='DataGridRow'>
    <Setter Property='MinHeight' Value='32'/>
    <Style.Triggers>
      <Trigger Property='IsSelected' Value='True'><Setter Property='Background' Value='#F2F9F9'/></Trigger>
    </Style.Triggers>
  </Style>
  <Style TargetType='DataGridCell'>
    <Setter Property='BorderThickness' Value='0'/>
    <Setter Property='Padding' Value='8,4'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='DataGridCell'>
          <Border Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>
            <ContentPresenter VerticalAlignment='Center'/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- TabControl -->
  <Style TargetType='TabControl'>
    <Setter Property='BorderBrush' Value='{StaticResource cBordeSuave}'/>
    <Setter Property='BorderThickness' Value='0,1,0,0'/>
    <Setter Property='Background' Value='White'/>
  </Style>
  <Style TargetType='TabItem'>
    <Setter Property='Padding' Value='12,6'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TabItem'>
          <Border x:Name='b' Padding='{TemplateBinding Padding}' BorderThickness='0,0,0,2' BorderBrush='Transparent' Background='Transparent'>
            <ContentPresenter ContentSource='Header' TextElement.Foreground='#5B6F72'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsSelected' Value='True'>
              <Setter TargetName='b' Property='BorderBrush' Value='#0F766E'/>
              <Setter Property='TextElement.FontWeight' Value='SemiBold'/>
            </Trigger>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#F2F6F6'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
    }
}
