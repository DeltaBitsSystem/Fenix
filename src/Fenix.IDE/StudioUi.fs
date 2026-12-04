namespace Fenix.IDE

open Fenix.Core
open Fenix.Layout
open Fenix.Dsl
open Fenix.Dsl.Props
open Fenix.Controls

module StudioType =
    let caption = 11f
    let label = 12f
    let body = 13f
    let heading = 15f
    let title = 18f

module StudioUi =
    let spacer () =
        vstack [ grow 1f; height 1f; shrink 1f ] []

    let iconButton (theme: Theme) icon (label: string) color available action =
        StudioIcon.button theme icon label color available action

    let keycap (theme: Theme) (shortcut: string) =
        text
            shortcut
            [ shrink 0f
              height 20f
              paddingHorizontal 4f
              cornerRadius 4f
              background { Color = theme.Surface }
              border
                  { Width = theme.BorderWidth
                    Color = theme.Chrome.Border }
              textStyle
                  { FontFamily = theme.Typography.MonoFamily
                    Size = StudioType.caption
                    Color = theme.Text.Muted.Color
                    Bold = false
                    Italic = false } ]

    let tab (theme: Theme) (label: string) active action =
        vstack
            [ heightFill; shrink 0f; align Align.Stretch ]
            [ button
                  label
                  [ grow 1f
                    shrink 0f
                    paddingHorizontal 10f
                    ghost
                    accessibleName label
                    textStyle
                        { toTextStyle theme.Text.Secondary with
                            Size = StudioType.label
                            Color =
                                if active then
                                    theme.Text.Primary.Color
                                else
                                    theme.Text.Muted.Color }
                    onClick action ]
              vstack
                  [ height 2f
                    shrink 0f
                    background
                        { Color =
                            if active then
                                theme.Text.Primary.Color
                            else
                                Color.Transparent } ]
                  [] ]

    let tabs (theme: Theme) (trailing: Element list) (items: Element list) =
        hstack
            [ height theme.Metrics.PanelHeaderHeight
              widthFill
              shrink 0f
              paddingHorizontal 4f
              align Align.Stretch
              background { Color = theme.Chrome.Toolbar } ]
            (items @ [ spacer () ] @ trailing)

    let header (theme: Theme) (title: string) (actions: Element list) =
        hstack
            [ height theme.Metrics.PanelHeaderHeight
              widthFill
              shrink 0f
              paddingLeft 12f
              paddingRight 4f
              gap 2f
              align Align.Center ]
            ([ text
                   title
                   [ shrink 0f
                     textStyle
                         { toTextStyle theme.Text.Primary with
                             Size = StudioType.label
                             Bold = true } ]
               spacer () ]
             @ actions)

    let section (theme: Theme) (title: string) =
        text
            title
            [ widthFill
              shrink 0f
              paddingTop 16f
              textAlign TextAlign.Left
              textStyle
                  { toTextStyle theme.Text.Primary with
                      Size = StudioType.label
                      Bold = true } ]

    let note (theme: Theme) (value: string) =
        text
            value
            [ widthFill
              shrink 0f
              textWrap true
              textAlign TextAlign.Left
              textStyle
                  { toTextStyle theme.Text.Muted with
                      Size = StudioType.caption } ]

    let row (theme: Theme) (label: string) action =
        button
            label
            [ widthFill
              height 28f
              shrink 0f
              paddingHorizontal 8f
              ghost
              textAlign TextAlign.Left
              textStyle
                  { toTextStyle theme.Text.Secondary with
                      Size = StudioType.label }
              onClick action ]

    let action (theme: Theme) (label: string) available handler =
        button
            label
            [ height 28f
              shrink 0f
              paddingHorizontal 10f
              enabled available
              textStyle
                  { toTextStyle theme.Text.Primary with
                      Size = StudioType.label }
              onClick handler ]

    let actions (children: Element list) =
        hstack [ widthFill; shrink 0f; gap 6f; wrap Wrap.Wrap ] children

    let segmented (theme: Theme) (options: (string * bool * (unit -> unit)) list) = Segmented.create theme options []

    let input (theme: Theme) (value: string) (placeholder: string) (props: Prop list) onChange =
        TextInput.create
            theme
            value
            placeholder
            ([ height 28f
               shrink 0f
               textStyle
                   { toTextStyle theme.Text.Primary with
                       Size = StudioType.body } ]
             @ props)
            onChange

    let field (theme: Theme) (caption: string) (input: Element) =
        vstack
            [ widthFill; shrink 0f; gap 4f ]
            [ text
                  caption
                  [ textAlign TextAlign.Left
                    textStyle
                        { toTextStyle theme.Text.Secondary with
                            Size = StudioType.caption } ]
              input ]

    let body (theme: Theme) (scrollKey: string) (children: Element list) =
        ScrollContainer.create
            theme
            [ key scrollKey
              direction Direction.Column
              grow 1f
              widthFill
              paddingHorizontal 12f
              paddingBottom 12f
              gap 8f
              overflow Overflow.Scroll ]
            children

    let panel (theme: Theme) (title: string) (headerActions: Element list) (content: Element) =
        vstack
            [ widthFill; heightFill; gap 0f; background { Color = theme.Chrome.Sidebar } ]
            [ header theme title headerActions; content ]
