namespace Polar_RC3_reader
{
    partial class Form1
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(Form1));
            this.Find_Btn = new System.Windows.Forms.Button();
            this.Log_RTB = new System.Windows.Forms.RichTextBox();
            this.HIDC_BTN = new System.Windows.Forms.Button();
            this.Ireport_Btn = new System.Windows.Forms.Button();
            this.ReadOutputInfo_btn = new System.Windows.Forms.Button();
            this.InspHID_Btn = new System.Windows.Forms.Button();
            this.RX_TX_Read_btn = new System.Windows.Forms.Button();
            this.Ex_to_file_Btn = new System.Windows.Forms.Button();
            this.Ex_to_Log_Btn = new System.Windows.Forms.Button();
            this.ExportXmlMap_Btn = new System.Windows.Forms.Button();
            this.SuspendLayout();
            // 
            // Find_Btn
            // 
            this.Find_Btn.Location = new System.Drawing.Point(12, 25);
            this.Find_Btn.Name = "Find_Btn";
            this.Find_Btn.Size = new System.Drawing.Size(161, 43);
            this.Find_Btn.TabIndex = 0;
            this.Find_Btn.Text = "Find RC3";
            this.Find_Btn.UseVisualStyleBackColor = true;
            this.Find_Btn.Click += new System.EventHandler(this.Find_Btn_Click);
            // 
            // Log_RTB
            // 
            this.Log_RTB.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom) 
            | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.Log_RTB.Location = new System.Drawing.Point(201, 25);
            this.Log_RTB.Name = "Log_RTB";
            this.Log_RTB.Size = new System.Drawing.Size(1083, 680);
            this.Log_RTB.TabIndex = 1;
            this.Log_RTB.Text = "";
            // 
            // HIDC_BTN
            // 
            this.HIDC_BTN.Location = new System.Drawing.Point(12, 69);
            this.HIDC_BTN.Name = "HIDC_BTN";
            this.HIDC_BTN.Size = new System.Drawing.Size(161, 43);
            this.HIDC_BTN.TabIndex = 2;
            this.HIDC_BTN.Text = "HID cabablities";
            this.HIDC_BTN.UseVisualStyleBackColor = true;
            this.HIDC_BTN.Click += new System.EventHandler(this.HIDC_BTN_Click);
            // 
            // Ireport_Btn
            // 
            this.Ireport_Btn.Location = new System.Drawing.Point(12, 157);
            this.Ireport_Btn.Name = "Ireport_Btn";
            this.Ireport_Btn.Size = new System.Drawing.Size(161, 43);
            this.Ireport_Btn.TabIndex = 3;
            this.Ireport_Btn.Text = "Input report";
            this.Ireport_Btn.UseVisualStyleBackColor = true;
            // 
            // ReadOutputInfo_btn
            // 
            this.ReadOutputInfo_btn.Location = new System.Drawing.Point(12, 201);
            this.ReadOutputInfo_btn.Name = "ReadOutputInfo_btn";
            this.ReadOutputInfo_btn.Size = new System.Drawing.Size(161, 43);
            this.ReadOutputInfo_btn.TabIndex = 4;
            this.ReadOutputInfo_btn.Text = "Read output info";
            this.ReadOutputInfo_btn.UseVisualStyleBackColor = true;
            this.ReadOutputInfo_btn.Click += new System.EventHandler(this.ReadOutputInfo_btn_Click);
            // 
            // InspHID_Btn
            // 
            this.InspHID_Btn.Location = new System.Drawing.Point(12, 113);
            this.InspHID_Btn.Name = "InspHID_Btn";
            this.InspHID_Btn.Size = new System.Drawing.Size(161, 43);
            this.InspHID_Btn.TabIndex = 6;
            this.InspHID_Btn.Text = "HID Interfaces";
            this.InspHID_Btn.UseVisualStyleBackColor = true;
            this.InspHID_Btn.Click += new System.EventHandler(this.InspHID_Btn_Click);
            // 
            // RX_TX_Read_btn
            // 
            this.RX_TX_Read_btn.Location = new System.Drawing.Point(12, 245);
            this.RX_TX_Read_btn.Name = "RX_TX_Read_btn";
            this.RX_TX_Read_btn.Size = new System.Drawing.Size(161, 43);
            this.RX_TX_Read_btn.TabIndex = 7;
            this.RX_TX_Read_btn.Text = "RX & TX data";
            this.RX_TX_Read_btn.UseVisualStyleBackColor = true;
            this.RX_TX_Read_btn.Click += new System.EventHandler(this.test_btn_Click_1);
            // 
            // Ex_to_file_Btn
            // 
            this.Ex_to_file_Btn.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            this.Ex_to_file_Btn.Location = new System.Drawing.Point(12, 289);
            this.Ex_to_file_Btn.Name = "Ex_to_file_Btn";
            this.Ex_to_file_Btn.Size = new System.Drawing.Size(161, 43);
            this.Ex_to_file_Btn.TabIndex = 8;
            this.Ex_to_file_Btn.Text = "Exercises to file";
            this.Ex_to_file_Btn.UseVisualStyleBackColor = true;
            this.Ex_to_file_Btn.Click += new System.EventHandler(this.Ex_to_file_Btn_Click);
            // 
            // Ex_to_Log_Btn
            // 
            this.Ex_to_Log_Btn.Location = new System.Drawing.Point(12, 333);
            this.Ex_to_Log_Btn.Name = "Ex_to_Log_Btn";
            this.Ex_to_Log_Btn.Size = new System.Drawing.Size(161, 43);
            this.Ex_to_Log_Btn.TabIndex = 9;
            this.Ex_to_Log_Btn.Text = "Exercies to log";
            this.Ex_to_Log_Btn.UseVisualStyleBackColor = true;
            this.Ex_to_Log_Btn.Click += new System.EventHandler(this.Ex_to_Log_Btn_Click);
            // 
            // ExportXmlMap_Btn
            // 
            this.ExportXmlMap_Btn.Location = new System.Drawing.Point(12, 377);
            this.ExportXmlMap_Btn.Name = "ExportXmlMap_Btn";
            this.ExportXmlMap_Btn.Size = new System.Drawing.Size(161, 43);
            this.ExportXmlMap_Btn.TabIndex = 10;
            this.ExportXmlMap_Btn.Text = "Exercies to XML & map";
            this.ExportXmlMap_Btn.UseVisualStyleBackColor = true;
            this.ExportXmlMap_Btn.Click += new System.EventHandler(this.ExportXmlMap_Btn_Click);
            // 
            // Form1
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(1296, 717);
            this.Controls.Add(this.ExportXmlMap_Btn);
            this.Controls.Add(this.Ex_to_Log_Btn);
            this.Controls.Add(this.Ex_to_file_Btn);
            this.Controls.Add(this.RX_TX_Read_btn);
            this.Controls.Add(this.InspHID_Btn);
            this.Controls.Add(this.ReadOutputInfo_btn);
            this.Controls.Add(this.Ireport_Btn);
            this.Controls.Add(this.HIDC_BTN);
            this.Controls.Add(this.Log_RTB);
            this.Controls.Add(this.Find_Btn);
            this.Icon = ((System.Drawing.Icon)(resources.GetObject("$this.Icon")));
            this.Name = "Form1";
            this.Text = "Polar RC3 GPS reader";
            this.ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.Button Find_Btn;
        private System.Windows.Forms.RichTextBox Log_RTB;
        private System.Windows.Forms.Button HIDC_BTN;
        private System.Windows.Forms.Button Ireport_Btn;
        private System.Windows.Forms.Button ReadOutputInfo_btn;
        private System.Windows.Forms.Button InspHID_Btn;
        private System.Windows.Forms.Button RX_TX_Read_btn;
        private System.Windows.Forms.Button Ex_to_file_Btn;
        private System.Windows.Forms.Button Ex_to_Log_Btn;
        private System.Windows.Forms.Button ExportXmlMap_Btn;
    }
}

